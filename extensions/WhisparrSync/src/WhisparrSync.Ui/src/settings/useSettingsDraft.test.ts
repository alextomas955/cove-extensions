// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { useQuery } from "@tanstack/react-query";
import { act, cleanup, renderHook, waitFor } from "@testing-library/react";

import {
  callsTo,
  errorAnswer,
  hostCalls,
  onRoute,
  resetHost,
  TRUNCATED_ANSWER,
} from "../common/lib/testHost";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import {
  callbackView,
  CONNECTED,
  monitoringView,
  NOTHING_COUNTED,
  savedAs,
  SETUP_READY,
  STORED_SETTINGS,
} from "../common/lib/testAnswers";
import { createSetupQueryClient } from "../common/lib/testSetup";
import {
  whisparrSyncGetMonitoringQueryKey,
  whisparrSyncGetSettingsOptions,
  whisparrSyncGetSettingsQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  type ConnectionTestView,
  type WhisparrSyncSettingsSaveResult,
} from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { useSettingsDraft } = await import("./useSettingsDraft");
const { useRegistration } = await import("./useRegistration");
const { useFolderAgreement } = await import("./useFolderAgreement");
const { useSyncLibrary } = await import("./useSyncLibrary");
const { useSetupCheck } = await import("./useSetupCheck");

// A save that stored everything it sent.
const SAVED = { kind: "answered", answer: { qualityProfileRefused: false } };

beforeEach(() => {
  resetHost();
  onRoute("POST", "connection/test", CONNECTED);
});

afterEach(cleanup);

// The draft over the settings read, as the page composes them once that read has answered.
function useDraft(): ReturnType<typeof useSettingsDraft> {
  return useSettingsDraft(useQuery(whisparrSyncGetSettingsOptions()).data ?? STORED_SETTINGS);
}

async function mount(client = createTestQueryClient()) {
  onRoute("GET", "settings", STORED_SETTINGS);
  const hook = renderHook(() => useDraft(), {
    wrapper: ({ children }) => withQueryClient(children, client),
  });
  await waitFor(() => {
    expect(callsTo("GET", "settings")).toHaveLength(1);
    expect(client.isFetching(), "the settings never arrived").toBe(0);
  });
  return hook;
}

// The page's other sections, mounted beside the draft so a re-read shows as a request they send.
async function mountWithSections() {
  onRoute("GET", "settings", STORED_SETTINGS);
  onRoute("GET", "callback/status", callbackView());
  onRoute("GET", "addressing/folder-mappings", { roots: [] });
  onRoute("GET", "sync/preview", NOTHING_COUNTED);
  const client = createTestQueryClient();
  const hook = renderHook(
    () => ({
      draft: useDraft(),
      registration: useRegistration(),
      folders: useFolderAgreement(),
      sync: useSyncLibrary(),
    }),
    { wrapper: ({ children }) => withQueryClient(children, client) },
  );
  await waitFor(() => {
    expect(callsTo("GET", "settings")).toHaveLength(1);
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

// The edit drops the answer from the screen, and Cove has recorded what the test found all the same.
test("a test of the stored connection makes the sections read again after an edit dropped its answer", async () => {
  const { hook } = await mountWithSections();
  const answer = Promise.withResolvers<ConnectionTestView>();
  onRoute("POST", "connection/test", () => answer.promise);

  act(() => {
    hook.result.current.draft.runTest();
  });
  act(() => {
    hook.result.current.draft.editKey("a-new-key");
  });
  answer.resolve(CONNECTED);

  await waitFor(() => {
    expect(callsTo("GET", "callback/status")).toHaveLength(2);
    expect(callsTo("GET", "settings")).toHaveLength(2);
  });
  expect(hook.result.current.draft.test.kind).toBe("atRest");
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
    expect(hook.result.current.draft.test.kind).toBe("answered");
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
  client.setQueryData(entityKey, monitoringView({ monitored: true }));
  onRoute("PUT", "settings", (call) =>
    savedAs(
      call.body !== null &&
        typeof call.body === "object" &&
        "connection" in call.body &&
        call.body.connection !== null
        ? {
            ...STORED_SETTINGS,
            connection: { ...STORED_SETTINGS.connection, address: "http://moved:6969" },
          }
        : { ...STORED_SETTINGS, upgradeBehavior: "replace" },
    ),
  );

  act(() => {
    hook.result.current.draft.edit({ upgradeBehavior: "replace" });
  });
  act(() => {
    hook.result.current.draft.saveDraft();
  });
  await waitFor(() => {
    expect(hook.result.current.draft.save).toMatchObject(SAVED);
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
test.each<[string, string, () => void, (sections: Sections) => void]>([
  [
    "a settings save",
    "PUT settings",
    () => {
      onRoute("PUT", "settings", errorAnswer(500));
    },
    (sections) => {
      sections.draft.saveDraft();
    },
  ],
  [
    "a connection test",
    "POST connection/test",
    () => {
      onRoute("POST", "connection/test", errorAnswer(500));
    },
    (sections) => {
      sections.draft.runTest();
    },
  ],
  [
    "a callback registration",
    "POST callback/register",
    () => {
      onRoute("POST", "callback/register", errorAnswer(500));
    },
    (sections) => {
      sections.registration.connect();
    },
  ],
  [
    "a folder path save",
    "PUT addressing/folder-mappings",
    () => {
      onRoute("PUT", "addressing/folder-mappings", errorAnswer(500));
    },
    (sections) => {
      sections.folders.save("/data", "/data/media");
    },
  ],
])(
  "%s that failed still marks the held setup reading stale",
  async (_named, request, failTheRoute, press) => {
    const { hook, client } = await mountWithSections();
    const setupKey = whisparrSyncGetSetupCheckQueryKey();
    client.setQueryData(setupKey, SETUP_READY);
    failTheRoute();

    act(() => {
      press(hook.result.current);
    });

    await waitFor(() => {
      expect(
        hostCalls
          .filter((call) => call.method !== "GET")
          .map((call) => `${call.method} ${call.route}`),
      ).toEqual([request]);
      expect(client.getQueryState(setupKey)?.isInvalidated).toBe(true);
    });
  },
);

async function withAnswer() {
  const hook = await mount();
  act(() => {
    hook.result.current.runTest();
  });
  await waitFor(() => {
    expect(hook.result.current.test.kind).toBe("answered");
  });
  return hook;
}

test("an address edit that does not move the address keeps the result on screen", async () => {
  const hook = await withAnswer();

  act(() => {
    hook.result.current.editAddress("HTTP://WHISPARR:6969/");
  });

  expect(hook.result.current.test.kind).toBe("answered");
});

test("emptying the address field retires the result", async () => {
  const hook = await withAnswer();

  act(() => {
    hook.result.current.editAddress("");
  });

  expect(hook.result.current.test.kind).toBe("atRest");
});

type Draft = ReturnType<typeof useSettingsDraft>;

const CONNECTION_EDITS: [string, (draft: Draft) => void][] = [
  [
    "another address",
    (draft) => {
      draft.editAddress("http://elsewhere:6969");
    },
  ],
  [
    "another key",
    (draft) => {
      draft.editKey("a-new-key");
    },
  ],
  [
    "the removal of the key",
    (draft) => {
      draft.clearStoredKey(true);
    },
  ],
];

test.each(CONNECTION_EDITS)("typing %s retires the result", async (_named, edit) => {
  const hook = await withAnswer();

  act(() => {
    edit(hook.result.current);
  });

  expect(hook.result.current.test.kind).toBe("atRest");
});

test("discarding a typed key retires the result of a test that used it", async () => {
  const hook = await mount();
  act(() => {
    hook.result.current.editKey("a-new-key");
  });
  act(() => {
    hook.result.current.runTest();
  });
  await waitFor(() => {
    expect(hook.result.current.test.kind).toBe("answered");
  });

  act(() => {
    hook.result.current.discard();
  });

  expect(hook.result.current.test.kind).toBe("atRest");
});

test.each(CONNECTION_EDITS)(
  "an answer that lands after the form holds %s is not shown",
  async (_named, edit) => {
    const client = createTestQueryClient();
    const hook = await mount(client);
    const answer = Promise.withResolvers<ConnectionTestView>();
    onRoute("POST", "connection/test", () => answer.promise);

    act(() => {
      hook.result.current.runTest();
    });
    act(() => {
      edit(hook.result.current);
    });
    answer.resolve(CONNECTED);

    await waitFor(() => {
      expect(client.isMutating(), "the test never answered").toBe(0);
    });
    expect(hook.result.current.test.kind).toBe("atRest");
  },
);

test("a test started while another is in flight supersedes it", async () => {
  const client = createTestQueryClient();
  const hook = await mount(client);
  const first = Promise.withResolvers<ConnectionTestView>();
  onRoute("POST", "connection/test", () => first.promise);
  act(() => {
    hook.result.current.runTest();
  });

  onRoute("POST", "connection/test", CONNECTED);
  act(() => {
    hook.result.current.runTest();
  });
  await waitFor(() => {
    expect(hook.result.current.test.kind).toBe("answered");
  });

  first.resolve({ ...CONNECTED, kind: "unreachable", version: null });
  await waitFor(() => {
    expect(client.isMutating(), "the superseded test never answered").toBe(0);
  });

  const { test: result } = hook.result.current;
  expect(result.kind === "answered" ? result.answer.kind : null).toBe("connected");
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
  onRoute("PUT", "settings", savedAs({ ...STORED_SETTINGS, webAddress: "http://localhost:6969" }));

  act(() => {
    hook.result.current.edit({ webAddress: "http://localhost:6969" });
  });
  act(() => {
    hook.result.current.saveDraft();
  });

  await waitFor(() => {
    expect(hook.result.current.save).toMatchObject(SAVED);
  });
  expect(callsTo("PUT", "settings")[0].body).toMatchObject({ webAddress: "http://localhost:6969" });
});

test("a setting changed while a save is in flight stays unsaved once the save lands", async () => {
  const hook = await mount();
  const saved = Promise.withResolvers<WhisparrSyncSettingsSaveResult>();
  onRoute("PUT", "settings", () => saved.promise);
  act(() => {
    hook.result.current.edit({ webAddress: "http://localhost:6969/" });
  });
  act(() => {
    hook.result.current.saveDraft();
  });
  await waitFor(() => {
    expect(callsTo("PUT", "settings")).toHaveLength(1);
  });

  act(() => {
    hook.result.current.edit({ upgradeBehavior: "replace" });
  });
  saved.resolve(savedAs({ ...STORED_SETTINGS, webAddress: "http://localhost:6969" }));

  await waitFor(() => {
    expect(hook.result.current.save).toMatchObject(SAVED);
  });
  expect(hook.result.current.draft).toMatchObject({
    webAddress: "http://localhost:6969",
    upgradeBehavior: "replace",
  });
});

test("a profile chosen while a save of another one is in flight still names the Whisparr it came from", async () => {
  const hook = await mount();
  const saved = Promise.withResolvers<WhisparrSyncSettingsSaveResult>();
  onRoute("PUT", "settings", () => saved.promise);
  const first = { id: 4, name: "HD-1080p" };
  const second = { id: 5, name: "Ultra-HD" };
  act(() => {
    hook.result.current.edit({
      qualityProfile: first,
      qualityProfileAddress: "http://whisparr:6969",
    });
  });
  act(() => {
    hook.result.current.saveDraft();
  });
  await waitFor(() => {
    expect(callsTo("PUT", "settings")).toHaveLength(1);
  });

  act(() => {
    hook.result.current.edit({
      qualityProfile: second,
      qualityProfileAddress: "http://whisparr:6969",
    });
  });
  saved.resolve(savedAs({ ...STORED_SETTINGS, qualityProfile: first }));
  await waitFor(() => {
    expect(hook.result.current.save).toMatchObject(SAVED);
  });
  act(() => {
    hook.result.current.saveDraft();
  });

  await waitFor(() => {
    expect(callsTo("PUT", "settings")).toHaveLength(2);
  });
  expect(callsTo("PUT", "settings")[1].body).toMatchObject({
    qualityProfile: second,
    qualityProfileAddress: "http://whisparr:6969",
  });
});

// Another tab can save a setting while this one holds an edit.
test("a setting saved elsewhere is not put back by a save of another one", async () => {
  const client = createTestQueryClient();
  const hook = await mount(client);
  act(() => {
    hook.result.current.edit({ webAddress: "http://localhost:6969" });
  });

  onRoute("GET", "settings", { ...STORED_SETTINGS, performersInWhisparr: "hiddenByWhisparr" });
  await act(() => client.invalidateQueries({ queryKey: whisparrSyncGetSettingsQueryKey() }));
  await waitFor(() => {
    expect(hook.result.current.draft.performersInWhisparr).toBe("hiddenByWhisparr");
  });
  onRoute("PUT", "settings", savedAs(STORED_SETTINGS));
  act(() => {
    hook.result.current.saveDraft();
  });

  await waitFor(() => {
    expect(callsTo("PUT", "settings")).toHaveLength(1);
  });
  expect(callsTo("PUT", "settings")[0].body).toMatchObject({
    webAddress: "http://localhost:6969",
    performersInWhisparr: null,
  });
});

// A control that returned to idle with nothing said would read as a click that never registered.
test("a save that failed reports the failure", async () => {
  const hook = await mount();
  onRoute("PUT", "settings", errorAnswer(500));

  act(() => {
    hook.result.current.edit({ upgradeBehavior: "replace" });
  });
  act(() => {
    hook.result.current.saveDraft();
  });

  await waitFor(() => {
    expect(hook.result.current.save.kind).toBe("unanswered");
  });
});

test("a connection test whose reply could not be read is a failed test", async () => {
  const hook = await mount();
  onRoute("POST", "connection/test", TRUNCATED_ANSWER);

  act(() => {
    hook.result.current.runTest();
  });

  await waitFor(() => {
    expect(hook.result.current.test.kind).toBe("unanswered");
  });
});

// A setup reading records the webhook status it found, so the status is read again when a new
// reading arrives. The reading already held when the hook mounted asks for nothing more.
test("the webhook status is read again when Check again takes a new setup reading", async () => {
  onRoute("GET", "callback/status", callbackView());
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
  onRoute("GET", "callback/status", callbackView());
  onRoute("GET", "setup", SETUP_READY);
  const hook = renderHook(() => ({ registration: useRegistration(), setup: useSetupCheck() }), {
    wrapper: ({ children }) => withQueryClient(children),
  });

  await waitFor(() => {
    expect(callsTo("GET", "callback/status")).toHaveLength(2);
  });
  expect(hook.result.current.registration.view).not.toBeNull();
});

test("a registration whose reply could not be read is a failed registration", async () => {
  onRoute("GET", "callback/status", callbackView());
  onRoute("POST", "callback/register", TRUNCATED_ANSWER);
  const hook = renderHook(() => useRegistration(), {
    wrapper: ({ children }) => withQueryClient(children),
  });
  await waitFor(() => {
    expect(hook.result.current.view).not.toBeNull();
  });

  act(() => {
    hook.result.current.connect();
  });

  await waitFor(() => {
    expect(hook.result.current.registerFailed).toBe(true);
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
    hook.result.current.edit({ upgradeBehavior: "replace" });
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
    qualityProfile: null,
    qualityProfileAddress: null,
    upgradeBehavior: "add",
    linkAfterScan: false,
    performersInWhisparr: "inScenesYouOwn",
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
      h.edit({ upgradeBehavior: "replace" });
    },
  ],
])("an edit to %s clears the report of the last save", async (_name, edit) => {
  const hook = await mount();
  onRoute("PUT", "settings", savedAs(STORED_SETTINGS));
  act(() => {
    hook.result.current.edit({ upgradeBehavior: "replace" });
  });
  act(() => {
    hook.result.current.saveDraft();
  });
  await waitFor(() => {
    expect(hook.result.current.save).toMatchObject(SAVED);
  });

  act(() => {
    edit(hook.result.current);
  });

  expect(hook.result.current.save.kind).toBe("atRest");
});
