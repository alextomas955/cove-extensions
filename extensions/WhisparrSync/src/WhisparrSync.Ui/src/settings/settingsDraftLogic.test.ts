import { describe, expect, it } from "vitest";

import type { WhisparrSyncSettingsView } from "../wire";
import {
  draftFor,
  shownDraft,
  testsStoredConnection,
  unsavedFields,
  unsavedSummary,
  writeRequestFor,
} from "./settingsDraftLogic";

const STORED: WhisparrSyncSettingsView = {
  connection: {
    address: "http://whisparr:6969",
    keyIsSet: true,
    recordedVersion: "5.0.0.1450",
    versionVerifiedAtUtc: "2026-06-24T11:56:00Z",
    lastReachableAtUtc: "2026-06-24T11:56:00Z",
  },
  upgradeBehavior: "add",
  webAddress: "",
  linkAfterScan: false,
};

const SAVED_DRAFT = draftFor(STORED);

describe("which members of a draft are unsaved", () => {
  it("is none of them for a draft seeded from what is stored", () => {
    expect(unsavedFields(STORED, SAVED_DRAFT)).toEqual([]);
  });

  it("is none of them before the settings have arrived, so an unread page shows no bar", () => {
    expect(unsavedFields(null, SAVED_DRAFT)).toEqual([]);
  });

  it("is not the address for a change that does not move it", () => {
    expect(unsavedFields(STORED, { ...SAVED_DRAFT, address: "HTTP://WHISPARR:6969/" })).toEqual([]);
  });

  it("is the address for a change that does", () => {
    expect(unsavedFields(STORED, { ...SAVED_DRAFT, address: "http://elsewhere:6969" })).toEqual([
      "address",
    ]);
  });

  it("is the key for a typed one and for a removal, and never for a blank field", () => {
    expect(unsavedFields(STORED, { ...SAVED_DRAFT, apiKey: "typed" })).toEqual(["apiKey"]);
    expect(unsavedFields(STORED, { ...SAVED_DRAFT, keyCleared: true })).toEqual(["apiKey"]);
    expect(unsavedFields(STORED, { ...SAVED_DRAFT, apiKey: "" })).toEqual([]);
  });

  it("is the replacement behaviour for one other than the stored value", () => {
    expect(unsavedFields(STORED, { ...SAVED_DRAFT, upgradeBehavior: "replace" })).toEqual([
      "upgradeBehavior",
    ]);
  });

  it("is linking after a scan for a choice other than the stored one", () => {
    expect(unsavedFields(STORED, { ...SAVED_DRAFT, linkAfterScan: true })).toEqual([
      "linkAfterScan",
    ]);
    expect(unsavedSummary(["linkAfterScan"])).toBe(
      "Linking new files after a scan is not saved yet.",
    );
  });

  it("is not the replacement behaviour before the settings have said what is stored", () => {
    expect(unsavedFields(STORED, { ...SAVED_DRAFT, upgradeBehavior: null })).toEqual([]);
  });
});

describe("the sentence the bar shows", () => {
  it("names every unsaved field and no field that is saved", () => {
    const summary = unsavedSummary(
      unsavedFields(STORED, { ...SAVED_DRAFT, address: "http://elsewhere:6969", apiKey: "typed" }),
    );

    expect(summary).toContain("Whisparr address");
    expect(summary).toContain("API key");
    expect(summary).not.toContain("replacement-file behaviour");
  });

  it("names the replacement behaviour when it is the field unsaved", () => {
    const summary = unsavedSummary(
      unsavedFields(STORED, { ...SAVED_DRAFT, upgradeBehavior: "replace" }),
    );

    expect(summary).toContain("replacement-file behaviour");
  });

  it("says nothing at all while nothing is unsaved", () => {
    expect(unsavedSummary(unsavedFields(STORED, SAVED_DRAFT))).toBe("");
  });
});

describe("the three things a save can do to the stored key", () => {
  // A blank field is the whole of "keep". A fourth value would be a key state nothing can ask for.
  it("keeps it for a blank field, and sends no key", () => {
    const request = writeRequestFor(STORED, {
      ...SAVED_DRAFT,
      address: "http://elsewhere:6969",
      apiKey: "",
    });

    expect(request.connection).toEqual({
      address: "http://elsewhere:6969",
      keyWrite: "keep",
      apiKey: null,
    });
  });

  it("clears it for a stored key marked for removal, and sends no key", () => {
    const request = writeRequestFor(STORED, { ...SAVED_DRAFT, keyCleared: true });

    expect(request.connection).toEqual({
      address: SAVED_DRAFT.address,
      keyWrite: "clear",
      apiKey: null,
    });
  });

  it("replaces it with a typed key", () => {
    const request = writeRequestFor(STORED, { ...SAVED_DRAFT, apiKey: "a-new-key" });

    expect(request.connection).toEqual({
      address: SAVED_DRAFT.address,
      keyWrite: "replace",
      apiKey: "a-new-key",
    });
  });
});

describe("what one save writes", () => {
  // A save of the replacement behaviour alone touches no connection.
  it("writes no connection for a save of the replacement behaviour alone", () => {
    const request = writeRequestFor(STORED, { ...SAVED_DRAFT, upgradeBehavior: "replace" });

    expect(request.connection).toBeNull();
    expect(request.upgradeBehavior).toBe("replace");
  });

  // The address travels in the spelling the field holds, and a spelling the server reads as the
  // same address reports nothing unsaved, so a save of some other field must not carry it.
  it("writes no connection for an address that differs only in ways that do not move it", () => {
    const request = writeRequestFor(STORED, {
      ...SAVED_DRAFT,
      address: "HTTP://WHISPARR:6969/",
      upgradeBehavior: "replace",
    });

    expect(request.connection).toBeNull();
  });

  it("writes the web address alone for a save of it alone, and names it in the bar", () => {
    const draft = { ...SAVED_DRAFT, webAddress: "http://localhost:6969" };

    expect(writeRequestFor(STORED, draft)).toEqual({
      connection: null,
      upgradeBehavior: null,
      webAddress: "http://localhost:6969",
      linkAfterScan: null,
    });
    expect(unsavedSummary(unsavedFields(STORED, draft))).toContain("Whisparr web address");
  });

  it("leaves the web address alone while it is not unsaved", () => {
    expect(writeRequestFor(STORED, { ...SAVED_DRAFT, apiKey: "typed" }).webAddress).toBeNull();
  });

  it("writes linking after a scan only while it is unsaved", () => {
    expect(writeRequestFor(STORED, { ...SAVED_DRAFT, linkAfterScan: true }).linkAfterScan).toBe(
      true,
    );
    expect(writeRequestFor(STORED, { ...SAVED_DRAFT, apiKey: "typed" }).linkAfterScan).toBeNull();
  });

  it("leaves the replacement behaviour alone while it is not unsaved", () => {
    expect(writeRequestFor(STORED, { ...SAVED_DRAFT, apiKey: "typed" }).upgradeBehavior).toBeNull();
  });
});

describe("whether Test asks about the stored connection", () => {
  it("asks about it when the form still describes what is stored", () => {
    expect(testsStoredConnection(STORED, SAVED_DRAFT)).toBe(true);
  });

  it("asks about the typed pair once the connection differs", () => {
    expect(testsStoredConnection(STORED, { ...SAVED_DRAFT, address: "http://other:1" })).toBe(
      false,
    );
    expect(testsStoredConnection(STORED, { ...SAVED_DRAFT, apiKey: "typed" })).toBe(false);
  });

  // The replacement behaviour is not part of the connection. A test that started asking about a
  // typed pair because a dropdown moved would refuse for want of a key nobody has.
  it("is not changed by an unsaved replacement behaviour", () => {
    expect(testsStoredConnection(STORED, { ...SAVED_DRAFT, upgradeBehavior: "replace" })).toBe(
      true,
    );
  });

  it("never asks about it when no key is stored to ask with", () => {
    const noKey: WhisparrSyncSettingsView = {
      ...STORED,
      connection: { ...STORED.connection, keyIsSet: false },
    };

    expect(testsStoredConnection(noKey, SAVED_DRAFT)).toBe(false);
    expect(testsStoredConnection(null, SAVED_DRAFT)).toBe(false);
  });
});

describe("the draft the form shows", () => {
  const typed = {
    address: "http://half-typed",
    apiKey: "",
    keyCleared: false,
    webAddress: null,
    linkAfterScan: null,
  };

  it("is the stored values when nothing has been entered", () => {
    expect(shownDraft(null, STORED).address).toBe("http://whisparr:6969");
  });

  // A first read can land while someone is mid-address. Overwriting the field would look like it
  // clearing itself.
  it("keeps what was entered before the stored values arrived", () => {
    expect(shownDraft({ ...typed, upgradeBehavior: null }, STORED).address).toBe(
      "http://half-typed",
    );
  });

  // Null is "not read yet", which is what keeps the control disabled. A form touched before the
  // read answers must still take the stored value, or the control never becomes usable.
  it("takes the stored replacement behaviour when the edit has none", () => {
    const stored = { ...STORED, upgradeBehavior: "replace" as const };

    expect(shownDraft({ ...typed, upgradeBehavior: null }, stored).upgradeBehavior).toBe("replace");
  });

  it("takes the stored choice to link after a scan when the edit has none", () => {
    const stored = { ...STORED, linkAfterScan: true };

    expect(shownDraft({ ...typed, upgradeBehavior: null }, stored).linkAfterScan).toBe(true);
  });

  // A blank web address asks the server to remove the stored one, so an edit made before the read
  // answered must not carry one.
  it("leaves the stored web address alone when the edit was made before it arrived", () => {
    const stored = { ...STORED, webAddress: "https://whisparr.example.net" };
    const shown = shownDraft({ ...typed, upgradeBehavior: null }, stored);

    expect(shown.webAddress).toBe("https://whisparr.example.net");
    expect(writeRequestFor(stored, shown).webAddress).toBeNull();
  });

  it("removes the stored web address for a field someone emptied", () => {
    const stored = { ...STORED, webAddress: "https://whisparr.example.net" };
    const shown = shownDraft({ ...typed, webAddress: "", upgradeBehavior: null }, stored);

    expect(writeRequestFor(stored, shown).webAddress).toBe("");
  });

  it("keeps a replacement behaviour once one has been chosen", () => {
    expect(shownDraft({ ...typed, upgradeBehavior: "replace" }, STORED).upgradeBehavior).toBe(
      "replace",
    );
  });
});
