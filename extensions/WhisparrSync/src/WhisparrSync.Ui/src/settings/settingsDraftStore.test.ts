import { describe, expect, it } from "vitest";

import type { WhisparrSyncSettingsView } from "../wire";
import { createSettingsDraftStore, INITIAL_SETTINGS_STATE } from "./settingsDraftStore";

const NOTHING_STORED: WhisparrSyncSettingsView = {
  connection: {
    address: "",
    keyIsSet: false,
    recordedVersion: null,
    versionVerifiedAtUtc: null,
    lastReachableAtUtc: null,
  },
  upgradeBehavior: "add",
};

describe("the state before a read and the state after an empty one", () => {
  // If the two coincided, a momentary blank would read as a report that nothing is configured.
  it("are different states", () => {
    const store = createSettingsDraftStore();
    store.beginRead();
    store.loaded(NOTHING_STORED);

    expect(store.getSnapshot()).not.toEqual(INITIAL_SETTINGS_STATE);
    expect(INITIAL_SETTINGS_STATE.settings).toBeNull();
    expect(store.getSnapshot().settings).not.toBeNull();
    expect(INITIAL_SETTINGS_STATE.read.reading).toBe(true);
    expect(store.getSnapshot().read.reading).toBe(false);
  });
});

describe("a read that answers after the operator has started typing", () => {
  // A first read can land while someone is mid-address. Overwriting the field would look like it
  // clearing itself.
  it("leaves what they entered alone", () => {
    const store = createSettingsDraftStore();
    store.editAddress("http://half-typed");
    store.loaded({
      ...NOTHING_STORED,
      connection: { ...NOTHING_STORED.connection, address: "http://stored:6969" },
    });

    expect(store.getSnapshot().draft.address).toBe("http://half-typed");
    expect(store.getSnapshot().settings?.connection.address).toBe("http://stored:6969");
  });

  it("seeds the form from the answer when nothing has been entered", () => {
    const store = createSettingsDraftStore();
    store.loaded({
      ...NOTHING_STORED,
      connection: { ...NOTHING_STORED.connection, address: "http://stored:6969" },
    });

    expect(store.getSnapshot().draft.address).toBe("http://stored:6969");
  });
});

describe("a read that failed over an answer already on screen", () => {
  it("keeps the answer and raises the failure beside it", () => {
    const store = createSettingsDraftStore();
    store.loaded(NOTHING_STORED);
    store.beginRead();
    store.readFailed("503 unavailable");

    expect(store.getSnapshot().settings).not.toBeNull();
    expect(store.getSnapshot().read).toEqual({ reading: false, failed: true, hasContent: true });
    expect(store.getSnapshot().readError).toBe("503 unavailable");
  });
});

describe("what an address edit does to the result on screen", () => {
  function withAnswer() {
    const store = createSettingsDraftStore();
    store.loaded({
      ...NOTHING_STORED,
      connection: { ...NOTHING_STORED.connection, address: "http://whisparr:6969" },
    });
    store.beginTest("http://whisparr:6969");
    store.answered("http://whisparr:6969", {
      kind: "connected",
      version: "5.0.0.1450",
      branch: "master",
      otherApplication: null,
      address: "http://whisparr:6969",
      missingSetting: null,
    });
    return store;
  }

  it("keeps it when the change does not move the address", () => {
    const store = withAnswer();
    store.editAddress("HTTP://WHISPARR:6969/");

    expect(store.getSnapshot().test.phase).toBe("answered");
  });

  it("retires it when the change does", () => {
    const store = withAnswer();
    store.editAddress("http://whisparr:6970");

    expect(store.getSnapshot().test.phase).toBe("none");
  });

  it("retires it when the field is emptied", () => {
    const store = withAnswer();
    store.editAddress("");

    expect(store.getSnapshot().test.phase).toBe("none");
  });
});

describe("the result an answer that lands late describes", () => {
  it("is the address the test was run against, not the field's current value", () => {
    const store = createSettingsDraftStore();
    store.loaded({
      ...NOTHING_STORED,
      connection: { ...NOTHING_STORED.connection, address: "http://whisparr:6969" },
    });
    store.beginTest("http://whisparr:6969");
    store.editAddress("http://elsewhere:6969");
    store.answered("http://whisparr:6969", {
      kind: "unreachable",
      version: null,
      branch: null,
      otherApplication: null,
      address: "http://whisparr:6969",
      missingSetting: null,
    });

    const state = store.getSnapshot();
    expect(state.draft.address).toBe("http://elsewhere:6969");
    expect(state.test.phase === "none" ? null : state.test.address).toBe("http://whisparr:6969");
  });
});

describe("the two contradictory things a user can ask of a stored key", () => {
  it("takes back a pending removal when a new key is typed", () => {
    const store = createSettingsDraftStore();
    store.loaded(NOTHING_STORED);
    store.clearStoredKey(true);
    store.editKey("a-new-key");

    expect(store.getSnapshot().draft).toMatchObject({ apiKey: "a-new-key", keyCleared: false });
  });

  it("drops a typed key when a removal is asked for", () => {
    const store = createSettingsDraftStore();
    store.loaded(NOTHING_STORED);
    store.editKey("a-new-key");
    store.clearStoredKey(true);

    expect(store.getSnapshot().draft).toMatchObject({ apiKey: "", keyCleared: true });
  });
});

describe("a save that failed", () => {
  it("returns the control to its prior state and says why", () => {
    const store = createSettingsDraftStore();
    store.loaded(NOTHING_STORED);
    store.beginSave();
    store.saveFailed("500 boom");

    expect(store.getSnapshot().save).toEqual({ status: "failed", message: "500 boom" });
  });
});

describe("discarding", () => {
  function edited() {
    const store = createSettingsDraftStore();
    store.loaded({
      connection: { ...NOTHING_STORED.connection, address: "http://three:6969", keyIsSet: true },
      upgradeBehavior: "add",
    });
    store.editAddress("http://edited:6969");
    store.editKey("a-key-never-saved");
    store.editBehavior("replace");
    return store;
  }

  it("returns every member of the draft to what is stored", () => {
    const store = edited();
    store.discard();

    expect(store.getSnapshot().draft).toEqual({
      address: "http://three:6969",
      apiKey: "",
      keyCleared: false,
      upgradeBehavior: "add",
    });
  });

  it("takes back a pending key removal", () => {
    const store = edited();
    store.clearStoredKey(true);
    store.discard();

    expect(store.getSnapshot().draft.keyCleared).toBe(false);
  });

  it("leaves the stored settings alone", () => {
    const store = edited();
    store.discard();

    expect(store.getSnapshot().settings?.connection.address).toBe("http://three:6969");
  });
});

describe("what an edit does to the outcome of the last save", () => {
  function saved() {
    const store = createSettingsDraftStore();
    store.loaded(NOTHING_STORED);
    store.beginSave();
    store.saved(NOTHING_STORED);
    return store;
  }

  // The bar reports a save until something is unsaved again, and it cannot report both at once.
  it("clears it, whichever control was used", () => {
    for (const edit of [
      (store: ReturnType<typeof saved>) => {
        store.editAddress("http://elsewhere:6969");
      },
      (store: ReturnType<typeof saved>) => {
        store.editKey("a-new-key");
      },
      (store: ReturnType<typeof saved>) => {
        store.clearStoredKey(true);
      },
      (store: ReturnType<typeof saved>) => {
        store.editBehavior("replace");
      },
    ]) {
      const store = saved();
      expect(store.getSnapshot().save).toEqual({ status: "saved" });

      edit(store);

      expect(store.getSnapshot().save).toEqual({ status: "idle" });
    }
  });
});

describe("the replacement behaviour before the settings have arrived", () => {
  // Null is "not read yet", which is what keeps the control disabled. A form touched before the
  // read answers must still take the stored value, or the control never becomes usable.
  it("is taken from a read that answers after the form was touched", () => {
    const store = createSettingsDraftStore();
    store.editAddress("http://half-typed");
    store.loaded({ ...NOTHING_STORED, upgradeBehavior: "replace" });

    expect(store.getSnapshot().draft.address).toBe("http://half-typed");
    expect(store.getSnapshot().draft.upgradeBehavior).toBe("replace");
  });

  it("is not overwritten once it has been chosen", () => {
    const store = createSettingsDraftStore();
    store.loaded(NOTHING_STORED);
    store.editBehavior("replace");
    store.loaded(NOTHING_STORED);

    expect(store.getSnapshot().draft.upgradeBehavior).toBe("replace");
  });
});
