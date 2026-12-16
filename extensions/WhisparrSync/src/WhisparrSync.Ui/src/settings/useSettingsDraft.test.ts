// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, renderHook, waitFor } from "@testing-library/react";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import { createSetupQueryClient, SETUP_READY } from "../common/lib/testSetup";
import {
  whisparrSyncGetMonitoringQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  type ConnectionTestView,
  type WhisparrSyncSettingsView,
} from "../wire";
import { writeRequestFor } from "./settingsDraftLogic";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { useSettingsDraft } = await import("./useSettingsDraft");
const { useRegistration } = await import("./useRegistration");
const { useFolderAgreement } = await import("./useFolderAgreement");
const { useSyncLibrary } = await import("./useSyncLibrary");
const { useSetupCheck } = await import("./useSetupCheck");

const STORED: WhisparrSyncSettingsView = {
  upgradeBehavior: "add",
  webAddress: "",
  linkAfterScan: false,
  connection: {
    address: "http://whisparr:6969",
    keyIsSet: true,
    recordedVersion: null,
    versionVerifiedAtUtc: null,
    lastReachableAtUtc: null,
  },
};

const NOTHING_STORED: WhisparrSyncSettingsView = {
  upgradeBehavior: "add",
  webAddress: "",
  linkAfterScan: false,
  connection: {
    address: "",
    keyIsSet: false,
    recordedVersion: null,
    versionVerifiedAtUtc: null,
    lastReachableAtUtc: null,
  },
};

function answerFor(address: string, kind: ConnectionTestView["kind"]): ConnectionTestView {
  return {
    kind,
    version: kind === "connected" ? "5.0.0.1450" : null,
    branch: null,
    otherApplication: null,
    address,
    missingSetting: null,
  };
}

const CALLBACK = {
  status: "registered",
  secretHeader: "X-Cove-Whisparr-Sync-Secret",
  secret: "secret",
  registeredAddress: "http://cove:5073/api/extensions/whisparrsync/callback",
  lastEventSecretPosition: "outOfBand",
  lastImportAtUtc: null,
  refusal: null,
  registrationIsSafe: true,
};

beforeEach(() => {
  resetHost();
  onRoute("POST", "connection/test", answerFor("http://whisparr:6969", "connected"));
});

afterEach(cleanup);

// A reply held until the test releases it, so the hook can be looked at while a request is in flight.
function held(): { reply: () => Promise<Response>; release: (value: unknown) => void } {
  let release: (value: unknown) => void = () => undefined;
  const pending = new Promise<unknown>((resolve) => {
    release = resolve;
  });
  return { reply: () => pending.then((value) => jsonResponse(value)), release };
}

async function mount(stored: WhisparrSyncSettingsView = STORED) {
  onRoute("GET", "settings", stored);
  const hook = renderHook(() => useSettingsDraft(), {
    wrapper: ({ children }) => withQueryClient(children),
  });
  await waitFor(() => {
    expect(hook.result.current.settings, "the settings never arrived").not.toBeNull();
  });
  return hook;
}

// The page's other sections, mounted beside the draft so a re-read shows as a request they send.
async function mountWithSections() {
  onRoute("GET", "settings", STORED);
  onRoute("GET", "callback/status", CALLBACK);
  onRoute("GET", "addressing/folder-mappings", { roots: [] });
  onRoute("GET", "sync/preview", { view: null, refusal: "none", syncRunning: false });
  const client = createTestQueryClient();
  const hook = renderHook(
    () => ({
      draft: useSettingsDraft(),
      registration: useRegistration(),
      folders: useFolderAgreement(),
      sync: useSyncLibrary(),
    }),
    { wrapper: ({ children }) => withQueryClient(children, client) },
  );
  await waitFor(() => {
    expect(hook.result.current.draft.settings).not.toBeNull();
    expect(hook.result.current.registration.view).not.toBeNull();
    expect(callsTo("GET", "addressing/folder-mappings")).toHaveLength(1);
    expect(callsTo("GET", "sync/preview")).toHaveLength(1);
  });
  return { hook, client };
}

// The stored test is followed by a new setup reading, which records the callback registration it
// finds on the instance, so the sections holding an answer from before it have to read again.
// Without it the webhook section goes on reporting a registration the instance no longer holds
// until a reload.
test("a test of the stored connection makes the page's sections read again", async () => {
  const { hook } = await mountWithSections();

  act(() => {
    hook.result.current.draft.runTest();
  });

  await waitFor(() => {
    expect(callsTo("GET", "callback/status")).toHaveLength(2);
    expect(callsTo("GET", "addressing/folder-mappings")).toHaveLength(2);
    expect(callsTo("GET", "settings")).toHaveLength(2);
    expect(callsTo("GET", "sync/preview")).toHaveLength(2);
  });
  expect(callsTo("POST", "connection/test")[0].body).toEqual({ address: null, apiKey: null });
});

// A test of an address typed into the form reached an instance the user may only be considering,
// and records nothing against the stored connection the sections read under.
test("a test of a typed address makes no section read again", async () => {
  const { hook, client } = await mountWithSections();

  act(() => {
    hook.result.current.draft.editAddress("http://elsewhere:6969");
  });
  act(() => {
    hook.result.current.draft.runTest();
  });

  await waitFor(() => {
    expect(hook.result.current.draft.test.phase).toBe("answered");
  });
  // A re-read starts in the same callback that records the answer, so none is in flight by now.
  expect(client.isFetching()).toBe(0);
  expect(callsTo("GET", "callback/status")).toHaveLength(1);
  expect(callsTo("GET", "settings")).toHaveLength(1);
});

test("a save that writes the connection makes the sections read again, and one that does not does not", async () => {
  const { hook, client } = await mountWithSections();
  // An entity page's answer, held in the cache from a visit before the settings page.
  const entityKey = whisparrSyncGetMonitoringQueryKey({ path: { kind: "studio", coveId: 7 } });
  client.setQueryData(entityKey, { monitored: true });
  onRoute("PUT", "settings", (call) =>
    jsonResponse(
      call.body !== null &&
        typeof call.body === "object" &&
        "connection" in call.body &&
        call.body.connection !== null
        ? { ...STORED, connection: { ...STORED.connection, address: "http://moved:6969" } }
        : { ...STORED, upgradeBehavior: "replace" },
    ),
  );

  act(() => {
    hook.result.current.draft.editBehavior("replace");
  });
  act(() => {
    hook.result.current.draft.saveDraft();
  });
  await waitFor(() => {
    expect(hook.result.current.draft.save).toEqual({ status: "saved" });
  });
  expect(client.isFetching()).toBe(0);
  expect(callsTo("GET", "callback/status")).toHaveLength(1);
  expect(client.getQueryState(entityKey)?.isInvalidated).toBe(false);

  act(() => {
    hook.result.current.draft.editAddress("http://moved:6969");
  });
  act(() => {
    hook.result.current.draft.saveDraft();
  });
  await waitFor(() => {
    expect(callsTo("GET", "callback/status")).toHaveLength(2);
  });
  // The saved answer is what is stored, so it is not read a second time.
  expect(callsTo("GET", "settings")).toHaveLength(1);
  // Described the previous instance, so the entity page reads it again on its next visit.
  expect(client.getQueryState(entityKey)?.isInvalidated).toBe(true);
});

type Sections = Awaited<ReturnType<typeof mountWithSections>>["hook"]["result"]["current"];

// The server drops its held setup reading once each of these routes has answered, whatever it
// answered, so the surfaces that read the setup have to read it again.
test.each<[string, string, string, (sections: Sections) => void]>([
  [
    "a settings save",
    "PUT",
    "settings",
    (sections) => {
      sections.draft.saveDraft();
    },
  ],
  [
    "a connection test",
    "POST",
    "connection/test",
    (sections) => {
      sections.draft.runTest();
    },
  ],
  [
    "a callback registration",
    "POST",
    "callback/register",
    (sections) => {
      sections.registration.register();
    },
  ],
  [
    "a folder path save",
    "PUT",
    "addressing/folder-mappings",
    (sections) => {
      sections.folders.save("/data");
    },
  ],
])(
  "%s that failed still marks the held setup reading stale",
  async (_named, method, route, press) => {
    const { hook, client } = await mountWithSections();
    const setupKey = whisparrSyncGetSetupCheckQueryKey();
    client.setQueryData(setupKey, SETUP_READY);
    onRoute(method, route, () => jsonResponse({ title: "Internal Server Error" }, 500));

    act(() => {
      press(hook.result.current);
    });

    await waitFor(() => {
      expect(callsTo(method, route)).toHaveLength(1);
      expect(client.getQueryState(setupKey)?.isInvalidated).toBe(true);
    });
  },
);

// If the two coincided, a momentary blank would read as a report that nothing is configured.
test("the state before a read and the state after an empty one differ", async () => {
  const read = held();
  onRoute("GET", "settings", read.reply);
  const hook = renderHook(() => useSettingsDraft(), {
    wrapper: ({ children }) => withQueryClient(children),
  });

  expect(hook.result.current.settings).toBeNull();
  expect(hook.result.current.readFailed).toBe(false);

  read.release(NOTHING_STORED);

  await waitFor(() => {
    expect(hook.result.current.settings).toEqual(NOTHING_STORED);
  });
});

// A first read can land while someone is mid-address. Overwriting the field would look like it
// clearing itself.
test("a read that answers after typing started leaves what was typed alone", async () => {
  const read = held();
  onRoute("GET", "settings", read.reply);
  const hook = renderHook(() => useSettingsDraft(), {
    wrapper: ({ children }) => withQueryClient(children),
  });

  act(() => {
    hook.result.current.editAddress("http://half-typed");
  });
  read.release(STORED);

  await waitFor(() => {
    expect(hook.result.current.settings?.connection.address).toBe("http://whisparr:6969");
  });
  expect(hook.result.current.draft.address).toBe("http://half-typed");
});

// A blank address sent with a typed key would take the stored address away.
test("a key typed before the read answered leaves the stored address alone", async () => {
  const read = held();
  onRoute("GET", "settings", read.reply);
  const hook = renderHook(() => useSettingsDraft(), {
    wrapper: ({ children }) => withQueryClient(children),
  });

  act(() => {
    hook.result.current.editKey("typed-key");
  });
  read.release(STORED);

  await waitFor(() => {
    expect(hook.result.current.settings).toEqual(STORED);
  });
  expect(writeRequestFor(STORED, hook.result.current.draft).connection).toEqual({
    address: "http://whisparr:6969",
    keyWrite: "replace",
    apiKey: "typed-key",
  });
});

test("a re-read that failed keeps the settings on screen and raises the failure beside them", async () => {
  const client = createTestQueryClient();
  onRoute("GET", "settings", STORED);
  const hook = renderHook(() => useSettingsDraft(), {
    wrapper: ({ children }) => withQueryClient(children, client),
  });
  await waitFor(() => {
    expect(hook.result.current.settings).not.toBeNull();
  });

  onRoute("GET", "settings", () => jsonResponse({ detail: "unavailable" }, 503));
  await act(() => client.refetchQueries());

  await waitFor(() => {
    expect(hook.result.current.readFailed).toBe(true);
  });
  expect(hook.result.current.settings).toEqual(STORED);
});

async function withAnswer() {
  const hook = await mount();
  act(() => {
    hook.result.current.runTest();
  });
  await waitFor(() => {
    expect(hook.result.current.test.phase).toBe("answered");
  });
  return hook;
}

test("an address edit that does not move the address keeps the result on screen", async () => {
  const hook = await withAnswer();

  act(() => {
    hook.result.current.editAddress("HTTP://WHISPARR:6969/");
  });

  expect(hook.result.current.test.phase).toBe("answered");
});

test("an address edit that moves the address retires the result", async () => {
  const hook = await withAnswer();

  act(() => {
    hook.result.current.editAddress("http://whisparr:6970");
  });

  expect(hook.result.current.test.phase).toBe("none");
});

test("emptying the address field retires the result", async () => {
  const hook = await withAnswer();

  act(() => {
    hook.result.current.editAddress("");
  });

  expect(hook.result.current.test.phase).toBe("none");
});

test("an answer that lands late describes the address the test ran against", async () => {
  const hook = await mount();
  const answer = held();
  onRoute("POST", "connection/test", answer.reply);

  act(() => {
    hook.result.current.runTest();
  });
  act(() => {
    hook.result.current.editAddress("http://elsewhere:6969");
  });
  answer.release(answerFor("http://whisparr:6969", "unreachable"));

  await waitFor(() => {
    expect(hook.result.current.test.phase).toBe("answered");
  });
  const { test: result, draft } = hook.result.current;
  expect(draft.address).toBe("http://elsewhere:6969");
  expect(result.phase === "none" ? null : result.address).toBe("http://whisparr:6969");
});

test("a test started while another is in flight supersedes it", async () => {
  const client = createTestQueryClient();
  onRoute("GET", "settings", STORED);
  const hook = renderHook(() => useSettingsDraft(), {
    wrapper: ({ children }) => withQueryClient(children, client),
  });
  await waitFor(() => {
    expect(hook.result.current.settings).not.toBeNull();
  });
  const first = held();
  onRoute("POST", "connection/test", first.reply);
  act(() => {
    hook.result.current.runTest();
  });

  onRoute("POST", "connection/test", answerFor("http://whisparr:6969", "connected"));
  act(() => {
    hook.result.current.runTest();
  });
  await waitFor(() => {
    expect(hook.result.current.test.phase).toBe("answered");
  });

  first.release(answerFor("http://whisparr:6969", "unreachable"));
  await waitFor(() => {
    expect(client.isMutating(), "the superseded test never answered").toBe(0);
  });

  const { test: result } = hook.result.current;
  expect(result.phase === "answered" ? result.result.kind : null).toBe("connected");
});

test("typing a key takes back a pending removal", async () => {
  const hook = await mount();

  act(() => {
    hook.result.current.clearStoredKey(true);
  });
  act(() => {
    hook.result.current.editKey("a-new-key");
  });

  expect(hook.result.current.draft).toMatchObject({ apiKey: "a-new-key", keyCleared: false });
});

test("asking for a removal drops a typed key", async () => {
  const hook = await mount();

  act(() => {
    hook.result.current.editKey("a-new-key");
  });
  act(() => {
    hook.result.current.clearStoredKey(true);
  });

  expect(hook.result.current.draft).toMatchObject({ apiKey: "", keyCleared: true });
});

test("a typed web address is the one a save sends", async () => {
  const hook = await mount();
  onRoute("PUT", "settings", { ...STORED, webAddress: "http://localhost:6969" });

  act(() => {
    hook.result.current.editWebAddress("http://localhost:6969");
  });
  act(() => {
    hook.result.current.saveDraft();
  });

  await waitFor(() => {
    expect(hook.result.current.save).toEqual({ status: "saved" });
  });
  expect(callsTo("PUT", "settings")[0].body).toMatchObject({ webAddress: "http://localhost:6969" });
});

// A control that returned to idle with nothing said would read as a click that never registered.
test("a save that failed says why", async () => {
  const hook = await mount();
  onRoute("PUT", "settings", () => jsonResponse({ detail: "boom" }, 500));

  act(() => {
    hook.result.current.editBehavior("replace");
  });
  act(() => {
    hook.result.current.saveDraft();
  });

  await waitFor(() => {
    expect(hook.result.current.save).toEqual({ status: "failed", message: "500 boom" });
  });
});

function unreadable(): Promise<Response> {
  return Promise.resolve(
    new Response("{ not json", { status: 200, headers: { "Content-Type": "application/json" } }),
  );
}

test("a connection test whose reply could not be read says so with no error class in front", async () => {
  const hook = await mount();
  onRoute("POST", "connection/test", unreadable);

  act(() => {
    hook.result.current.runTest();
  });

  await waitFor(() => {
    expect(hook.result.current.test.phase).toBe("failed");
  });
  const { test: result } = hook.result.current;
  expect(result.phase === "failed" ? result.message : null).toMatch(
    /^the server's reply could not be read: /,
  );
});

// A setup reading records the webhook status it found, so the status is read again when a new
// reading arrives. The reading already held when the hook mounted asks for nothing more.
test("the webhook status is read again when Check again takes a new setup reading", async () => {
  onRoute("GET", "callback/status", CALLBACK);
  onRoute("GET", "setup", SETUP_READY);
  onRoute("POST", "setup/check", { ...SETUP_READY, checkedAtUtc: "2026-12-01T10:00:00Z" });
  const client = createSetupQueryClient(SETUP_READY);
  const hook = renderHook(() => ({ registration: useRegistration(), setup: useSetupCheck() }), {
    wrapper: ({ children }) => withQueryClient(children, client),
  });
  await waitFor(() => {
    expect(hook.result.current.registration.view).not.toBeNull();
    expect(hook.result.current.setup.view).not.toBeNull();
  });
  expect(callsTo("GET", "callback/status")).toHaveLength(1);

  act(() => {
    hook.result.current.setup.checkAgain();
  });

  await waitFor(() => {
    expect(callsTo("GET", "callback/status")).toHaveLength(2);
  });
});

// Opening the page reads both at once, and the setup reading may record its finding after the
// status was read.
test("the webhook status is read again when the first setup reading arrives after it", async () => {
  onRoute("GET", "callback/status", CALLBACK);
  onRoute("GET", "setup", SETUP_READY);
  const hook = renderHook(() => ({ registration: useRegistration(), setup: useSetupCheck() }), {
    wrapper: ({ children }) => withQueryClient(children),
  });

  await waitFor(() => {
    expect(callsTo("GET", "callback/status")).toHaveLength(2);
  });
  expect(hook.result.current.registration.view).not.toBeNull();
});

test("a registration whose reply could not be read says so with no error class in front", async () => {
  onRoute("GET", "callback/status", CALLBACK);
  onRoute("POST", "callback/register", unreadable);
  const hook = renderHook(() => useRegistration(), {
    wrapper: ({ children }) => withQueryClient(children),
  });
  await waitFor(() => {
    expect(hook.result.current.view).not.toBeNull();
  });

  act(() => {
    hook.result.current.register();
  });

  await waitFor(() => {
    expect(hook.result.current.registerError).toMatch(/^the server's reply could not be read: /);
  });
});

async function edited() {
  const hook = await mount();
  act(() => {
    hook.result.current.editAddress("http://edited:6969");
  });
  act(() => {
    hook.result.current.editKey("a-key-never-saved");
  });
  act(() => {
    hook.result.current.editBehavior("replace");
  });
  return hook;
}

test("discarding returns every member of the draft to what is stored", async () => {
  const hook = await edited();

  act(() => {
    hook.result.current.discard();
  });

  expect(hook.result.current.draft).toEqual({
    address: "http://whisparr:6969",
    apiKey: "",
    keyCleared: false,
    webAddress: "",
    upgradeBehavior: "add",
    linkAfterScan: false,
  });
});

test("discarding takes back a pending key removal", async () => {
  const hook = await edited();
  act(() => {
    hook.result.current.clearStoredKey(true);
  });

  act(() => {
    hook.result.current.discard();
  });

  expect(hook.result.current.draft.keyCleared).toBe(false);
});

test("discarding leaves the stored settings alone", async () => {
  const hook = await edited();

  act(() => {
    hook.result.current.discard();
  });

  expect(hook.result.current.settings?.connection.address).toBe("http://whisparr:6969");
  expect(callsTo("PUT", "settings")).toHaveLength(0);
});

// The bar reports a save until something is unsaved again, and it cannot report both at once.
test.each([
  [
    "the address",
    (h: ReturnType<typeof useSettingsDraft>) => {
      h.editAddress("http://x:6969");
    },
  ],
  [
    "the key",
    (h: ReturnType<typeof useSettingsDraft>) => {
      h.editKey("a-new-key");
    },
  ],
  [
    "the key removal",
    (h: ReturnType<typeof useSettingsDraft>) => {
      h.clearStoredKey(true);
    },
  ],
  [
    "the behaviour",
    (h: ReturnType<typeof useSettingsDraft>) => {
      h.editBehavior("replace");
    },
  ],
])("an edit to %s clears the report of the last save", async (_name, edit) => {
  const hook = await mount();
  onRoute("PUT", "settings", STORED);
  act(() => {
    hook.result.current.editBehavior("replace");
  });
  act(() => {
    hook.result.current.saveDraft();
  });
  await waitFor(() => {
    expect(hook.result.current.save).toEqual({ status: "saved" });
  });

  act(() => {
    edit(hook.result.current);
  });

  expect(hook.result.current.save).toEqual({ status: "idle" });
});
