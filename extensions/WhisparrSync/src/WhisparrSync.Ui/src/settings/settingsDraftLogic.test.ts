import { describe, expect, it } from "vitest";

import { STORED_SETTINGS } from "../common/lib/testAnswers";
import type { WhisparrSyncSettingsView } from "../wire";
import {
  draftFor,
  isFirstRun,
  refusedChoicesSummary,
  testsStoredConnection,
  unsavedFields,
  unsavedSummary,
  writeRequestFor,
  type SettingsDraft,
} from "./settingsDraftLogic";

const SAVED_DRAFT = draftFor(STORED_SETTINGS);

describe("which members of a draft are unsaved", () => {
  it("is none of them for a draft seeded from what is stored", () => {
    expect(unsavedFields(STORED_SETTINGS, SAVED_DRAFT)).toEqual([]);
  });

  it("is not the address for a change that does not move it", () => {
    expect(
      unsavedFields(STORED_SETTINGS, { ...SAVED_DRAFT, address: "HTTP://WHISPARR:6969/" }),
    ).toEqual([]);
  });

  it("is the address for a change that does", () => {
    expect(
      unsavedFields(STORED_SETTINGS, { ...SAVED_DRAFT, address: "http://elsewhere:6969" }),
    ).toEqual(["address"]);
  });

  // Both addresses can carry a path behind a reverse proxy, where its case can matter.
  it("is either address for a change of letter case in its path", () => {
    const stored: WhisparrSyncSettingsView = {
      ...STORED_SETTINGS,
      connection: { ...STORED_SETTINGS.connection, address: "http://nas/Whisparr" },
      webAddress: "https://nas/Whisparr",
    };

    expect(
      unsavedFields(stored, {
        ...draftFor(stored),
        address: "http://nas/whisparr",
        webAddress: "https://nas/whisparr",
      }),
    ).toEqual(["address", "webAddress"]);
  });

  it("is the key for a typed one and for a removal, and never for a blank field", () => {
    expect(unsavedFields(STORED_SETTINGS, { ...SAVED_DRAFT, apiKey: "typed" })).toEqual(["apiKey"]);
    expect(unsavedFields(STORED_SETTINGS, { ...SAVED_DRAFT, keyCleared: true })).toEqual([
      "apiKey",
    ]);
    expect(unsavedFields(STORED_SETTINGS, { ...SAVED_DRAFT, apiKey: "" })).toEqual([]);
  });

  it("is the replacement behaviour for one other than the stored value", () => {
    expect(unsavedFields(STORED_SETTINGS, { ...SAVED_DRAFT, upgradeBehavior: "replace" })).toEqual([
      "upgradeBehavior",
    ]);
  });

  it("is linking after a scan for a choice other than the stored one", () => {
    expect(unsavedFields(STORED_SETTINGS, { ...SAVED_DRAFT, linkAfterScan: true })).toEqual([
      "linkAfterScan",
    ]);
    expect(unsavedSummary(["linkAfterScan"])).toBe(
      "Linking new files after a scan is not saved yet.",
    );
  });
});

describe("what an add names in Whisparr", () => {
  const stored: WhisparrSyncSettingsView = {
    ...STORED_SETTINGS,
    qualityProfile: { id: 4, name: "HD-1080p" },
    rootFolder: "/archive",
  };
  const chosen = {
    ...draftFor(stored),
    qualityProfile: { id: 5, name: "Ultra-HD" },
    rootFolder: "/media",
    addChoicesAddress: "http://whisparr:6969",
  };

  it("is saved with the Whisparr it was chosen from, and named in the order it stands in", () => {
    expect(
      unsavedSummary(
        unsavedFields(stored, { ...chosen, webAddress: "http://nas", upgradeBehavior: "replace" }),
      ),
    ).toBe(
      'The Whisparr web address, the quality profile, the root folder and "When Whisparr replaces a file" are not saved yet.',
    );
    expect(writeRequestFor(stored, chosen)).toMatchObject({
      qualityProfile: { id: 5, name: "Ultra-HD" },
      rootFolder: "/media",
      addChoicesAddress: "http://whisparr:6969",
    });
  });

  it("is cleared by a choice of the default", () => {
    expect(
      writeRequestFor(stored, { ...chosen, qualityProfile: null, rootFolder: null }),
    ).toMatchObject({ qualityProfile: { id: 0, name: "" }, rootFolder: "" });
  });

  it("is left out of a save that changes the Whisparr address", () => {
    const moved = { ...chosen, address: "http://elsewhere:6969", apiKey: "typed" };

    expect(unsavedFields(stored, moved)).toEqual(["address", "apiKey"]);
    expect(writeRequestFor(stored, moved)).toMatchObject({
      qualityProfile: null,
      rootFolder: null,
      addChoicesAddress: null,
    });
  });

  it("is named alone where the server did not take it", () => {
    const refused = (draft: Partial<SettingsDraft>) =>
      refusedChoicesSummary(writeRequestFor(stored, { ...draftFor(stored), ...draft }));

    expect(refused(chosen)).toBe(
      "The quality profile and root folder were not saved, because the Whisparr address changed. Choose them again.",
    );
    expect(refused({ qualityProfile: null })).toBe(
      "The quality profile was not saved, because the Whisparr address changed. Choose it again.",
    );
    expect(refused({ rootFolder: null })).toBe(
      "The root folder was not saved, because the Whisparr address changed. Choose it again.",
    );
  });
});

describe("the sentence the bar shows", () => {
  it("names every unsaved field and no field that is saved", () => {
    const summary = unsavedSummary(
      unsavedFields(STORED_SETTINGS, {
        ...SAVED_DRAFT,
        address: "http://elsewhere:6969",
        apiKey: "typed",
      }),
    );

    expect(summary).toContain("Whisparr address");
    expect(summary).toContain("API key");
    expect(summary.toLowerCase()).not.toContain("what happens when whisparr replaces a file");
  });

  it("names the replacement behaviour when it is the field unsaved", () => {
    const summary = unsavedSummary(
      unsavedFields(STORED_SETTINGS, { ...SAVED_DRAFT, upgradeBehavior: "replace" }),
    );

    expect(summary).toContain('"When Whisparr replaces a file" is not saved yet.');
  });

  it("says nothing at all while nothing is unsaved", () => {
    expect(unsavedSummary(unsavedFields(STORED_SETTINGS, SAVED_DRAFT))).toBe("");
  });
});

describe("the three things a save can do to the stored key", () => {
  // A blank field is the whole of "keep". A fourth value would be a key state nothing can ask for.
  it("keeps it for a blank field, and sends no key", () => {
    const request = writeRequestFor(STORED_SETTINGS, {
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
    const request = writeRequestFor(STORED_SETTINGS, { ...SAVED_DRAFT, keyCleared: true });

    expect(request.connection).toEqual({
      address: SAVED_DRAFT.address,
      keyWrite: "clear",
      apiKey: null,
    });
  });

  it("replaces it with a typed key", () => {
    const request = writeRequestFor(STORED_SETTINGS, { ...SAVED_DRAFT, apiKey: "a-new-key" });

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
    const request = writeRequestFor(STORED_SETTINGS, {
      ...SAVED_DRAFT,
      upgradeBehavior: "replace",
    });

    expect(request.connection).toBeNull();
    expect(request.upgradeBehavior).toBe("replace");
  });

  // The address travels in the spelling the field holds, and a spelling the server reads as the
  // same address reports nothing unsaved, so a save of some other field must not carry it.
  it("writes no connection for an address that differs only in ways that do not move it", () => {
    const request = writeRequestFor(STORED_SETTINGS, {
      ...SAVED_DRAFT,
      address: "HTTP://WHISPARR:6969/",
      upgradeBehavior: "replace",
    });

    expect(request.connection).toBeNull();
  });

  it("writes the web address alone for a save of it alone, and names it in the bar", () => {
    const draft = { ...SAVED_DRAFT, webAddress: "http://localhost:6969" };

    expect(writeRequestFor(STORED_SETTINGS, draft)).toEqual({
      connection: null,
      upgradeBehavior: null,
      webAddress: "http://localhost:6969",
      linkAfterScan: null,
      performersInWhisparr: null,
      qualityProfile: null,
      rootFolder: null,
      addChoicesAddress: null,
    });
    expect(unsavedSummary(unsavedFields(STORED_SETTINGS, draft))).toContain("Whisparr web address");
  });

  it("leaves the web address alone while it is not unsaved", () => {
    expect(
      writeRequestFor(STORED_SETTINGS, { ...SAVED_DRAFT, apiKey: "typed" }).webAddress,
    ).toBeNull();
  });

  it("writes linking after a scan only while it is unsaved", () => {
    expect(
      writeRequestFor(STORED_SETTINGS, { ...SAVED_DRAFT, linkAfterScan: true }).linkAfterScan,
    ).toBe(true);
    expect(
      writeRequestFor(STORED_SETTINGS, { ...SAVED_DRAFT, apiKey: "typed" }).linkAfterScan,
    ).toBeNull();
  });

  it("leaves the replacement behaviour alone while it is not unsaved", () => {
    expect(
      writeRequestFor(STORED_SETTINGS, { ...SAVED_DRAFT, apiKey: "typed" }).upgradeBehavior,
    ).toBeNull();
  });
});

describe("whether Test asks about the stored connection", () => {
  it("asks about it when the form still describes what is stored", () => {
    expect(testsStoredConnection(STORED_SETTINGS, SAVED_DRAFT)).toBe(true);
  });

  it("asks about the typed pair once the connection differs", () => {
    expect(
      testsStoredConnection(STORED_SETTINGS, { ...SAVED_DRAFT, address: "http://other:1" }),
    ).toBe(false);
    expect(testsStoredConnection(STORED_SETTINGS, { ...SAVED_DRAFT, apiKey: "typed" })).toBe(false);
  });

  // The replacement behaviour is not part of the connection. A test that started asking about a
  // typed pair because a dropdown moved would refuse for want of a key nobody has.
  it("is not changed by an unsaved replacement behaviour", () => {
    expect(
      testsStoredConnection(STORED_SETTINGS, { ...SAVED_DRAFT, upgradeBehavior: "replace" }),
    ).toBe(true);
  });
});

describe("whether the page is on its first run", () => {
  const without = (connection: Partial<WhisparrSyncSettingsView["connection"]>) => ({
    ...STORED_SETTINGS,
    connection: { ...STORED_SETTINGS.connection, ...connection },
  });

  it("is until both an address and a key are stored", () => {
    expect(isFirstRun(without({ address: "", keyIsSet: false }))).toBe(true);
    expect(isFirstRun(without({ keyIsSet: false }))).toBe(true);
    expect(isFirstRun(STORED_SETTINGS)).toBe(false);
  });
});
