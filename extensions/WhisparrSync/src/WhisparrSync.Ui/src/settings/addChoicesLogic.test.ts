import { describe, expect, it } from "vitest";

import { addChoices } from "../common/lib/testAnswers";
import type { AddChoicesView } from "../wire";
import {
  offersRootFolders,
  profileFor,
  qualityProfileField,
  rootFolderField,
  rootFolderFor,
  type AddChoicesState,
} from "./addChoicesLogic";

const VIEW = addChoices({
  qualityProfiles: [
    { id: 5, name: "Ultra-HD" },
    { id: 1, name: "Any" },
    { id: 4, name: "HD-1080p" },
  ],
  defaultQualityProfileId: 1,
  rootFolders: [
    { path: "/media", accessible: true, freeSpace: 12 },
    { path: "/usb", accessible: false, freeSpace: 7 },
    { path: "/archive", accessible: true, freeSpace: null },
  ],
  defaultRootFolder: "/media",
});

const READ: AddChoicesState = {
  view: VIEW,
  reading: false,
  addressEdited: false,
  checkAgainOffered: true,
};
const READING: AddChoicesState = { ...READ, view: null, reading: true };
const NOT_READ: AddChoicesState = { ...READ, view: null };
const holding = (overrides: Partial<AddChoicesView>): AddChoicesState => ({
  ...READ,
  view: { ...VIEW, ...overrides },
});

const HD = { id: 4, name: "HD-1080p" };
const GONE = { id: 9, name: "HD Films" };
const MANAGE = "Add or remove root folders in Whisparr's Settings → Media Management.";

const rootFolder = (chosen: string | null, state = READ, profile: typeof HD | null = null) =>
  rootFolderField(chosen, profile, state, (bytes) => `${String(bytes)} TB`);

describe("the quality profile", () => {
  it("lists the profiles by name, with the default marked and chosen while nothing is stored", () => {
    const field = qualityProfileField(null, READ);

    expect(field.options.map(({ value, label }) => [value, label])).toEqual([
      ["", "Any (default)"],
      ["4", "HD-1080p"],
      ["5", "Ultra-HD"],
    ]);
    expect(field).toMatchObject({ value: "", disabled: false, problem: null, note: null });
  });

  it("shows the stored one", () => {
    expect(qualityProfileField(HD, READ).value).toBe("4");
    expect(qualityProfileField({ id: 1, name: "Any" }, READ).value).toBe("");
  });

  it("keeps one that is gone chosen, says so, and does not offer it again", () => {
    const field = qualityProfileField(GONE, READ);

    expect(field.value).toBe("9");
    expect(field.options[0]).toEqual({
      value: "9",
      label: "HD Films - no longer in Whisparr",
      disabled: true,
    });
    expect(field.problem).toBe(
      "Choose another profile. Until then, Cove adds nothing to Whisparr.",
    );
  });

  it.each([
    { when: "being read", state: READING, chosen: HD, shows: "HD-1080p", note: null },
    {
      when: "being read with nothing stored",
      state: READING,
      chosen: null,
      shows: "Default",
      note: null,
    },
    {
      when: "not read",
      state: NOT_READ,
      chosen: HD,
      shows: "HD-1080p",
      note: "Cove could not read Whisparr's quality profiles. Select Check again above.",
    },
    {
      when: "not read, with no Check again on the page",
      state: { ...NOT_READ, checkAgainOffered: false },
      chosen: null,
      shows: "Default",
      note: "Cove could not read Whisparr's quality profiles.",
    },
    {
      when: "empty",
      state: holding({ qualityProfiles: [], defaultQualityProfileId: null }),
      chosen: null,
      shows: "None",
      note: "Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.",
    },
  ])("is off while the list is $when", ({ state, chosen, shows, note }) => {
    const field = qualityProfileField(chosen, state);

    expect(field.disabled).toBe(true);
    expect(field.options.map(({ label }) => label)).toEqual([shows]);
    expect(field.problem).toBeNull();
    expect(field.note).toBe(note);
  });

  it("is off while the Whisparr address is changed, and says only what to do about that", () => {
    const field = qualityProfileField(GONE, { ...READ, addressEdited: true });

    expect(field.disabled).toBe(true);
    expect(field.value).toBe("9");
    expect(field.problem).toBeNull();
    expect(field.note).toBe("Save the new Whisparr address first.");
  });
});

describe("the root folder", () => {
  it("lists the folders by path, with their free space, and offers none Whisparr cannot reach", () => {
    expect(rootFolder(null)).toEqual({
      value: "",
      options: [
        { value: "/archive", label: "/archive", disabled: false },
        { value: "", label: "/media (default) - 12 TB free", disabled: false },
        { value: "/usb", label: "/usb - Unavailable", disabled: true },
      ],
      disabled: false,
      problem: null,
      note: MANAGE,
    });
  });

  it("keeps one that is gone chosen, and says what Cove does until another is", () => {
    const field = rootFolder("/films");

    expect(field.value).toBe("/films");
    expect(field.options[0].label).toBe("/films - no longer in Whisparr");
    expect(field.problem).toBe(
      "Choose another root folder. Until then, Cove adds nothing for studios and performers you have no files of.",
    );
    expect(field.note).toBe(MANAGE);
  });

  it("says that Cove still uses one Whisparr cannot reach, chosen or not", () => {
    const stillUsed =
      "Cove still uses this folder, but Whisparr cannot put downloads in it. Choose another, or make it available again.";
    const usbFirst = holding({ defaultRootFolder: "/usb" });

    expect(rootFolder("/usb").problem).toBe(stillUsed);
    expect(rootFolder(null, usbFirst).problem).toBe(stillUsed);
    expect(rootFolder(null, usbFirst).options.at(-1)?.label).toBe("/usb (default) - Unavailable");
  });

  it("says only what to choose while the chosen profile is gone too, because Cove then adds nothing", () => {
    expect(rootFolder("/films", READ, GONE).problem).toBe("Choose another root folder.");
    expect(rootFolder("/usb", READ, GONE).problem).toBe(
      "Choose another, or make it available again.",
    );
  });

  it("keeps the line about Whisparr's own page while the list is read, and drops it once that failed", () => {
    expect(rootFolder("/archive", READING).note).toBe(MANAGE);
    expect(rootFolder("/archive", NOT_READ).note).toBe(
      "Cove could not read Whisparr's root folders. Select Check again above.",
    );
    expect(rootFolder("/archive", { ...READING, addressEdited: true }).note).toBe(
      "Save the new Whisparr address first.",
    );
  });

  it("is offered where Whisparr has several, or has lost the chosen one", () => {
    const one = addChoices();

    expect(offersRootFolders(null, VIEW)).toBe(true);
    expect(offersRootFolders(null, one)).toBe(false);
    expect(offersRootFolders("/media", one)).toBe(false);
    expect(offersRootFolders("/films", one)).toBe(true);
    expect(offersRootFolders("/films", addChoices({ rootFolders: [] }))).toBe(false);
    expect(offersRootFolders("/films", null)).toBe(false);
  });
});

describe("a choice", () => {
  it("of the default asks for none, unless the default is what is stored", () => {
    expect(profileFor("", HD, VIEW)).toBeNull();
    expect(profileFor("", { id: 1, name: "Any" }, VIEW)).toEqual({ id: 1, name: "Any" });
    expect(rootFolderFor("", "/archive", VIEW)).toBeNull();
    expect(rootFolderFor("", "/media", VIEW)).toBe("/media");
  });

  it("of another carries what Whisparr calls it", () => {
    expect(profileFor("4", null, VIEW)).toEqual(HD);
    expect(rootFolderFor("/archive", null, VIEW)).toBe("/archive");
  });
});
