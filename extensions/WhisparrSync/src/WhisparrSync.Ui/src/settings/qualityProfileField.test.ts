import { describe, expect, it } from "vitest";

import { qualityProfiles } from "../common/lib/testAnswers";
import { profileFor, qualityProfileField, type QualityProfileState } from "./qualityProfileField";

const VIEW = qualityProfiles({
  qualityProfiles: [
    { id: 5, name: "Ultra-HD", cutoffName: "WEBDL-2160p" },
    { id: 1, name: "Any", cutoffName: null },
    { id: 4, name: "HD-1080p", cutoffName: "WEBDL-1080p" },
  ],
  defaultQualityProfileId: 1,
});

const READ: QualityProfileState = {
  view: VIEW,
  reading: false,
  addressEdited: false,
  checkAgainOffered: true,
};
const READING: QualityProfileState = { ...READ, view: null, reading: true };
const NOT_READ: QualityProfileState = { ...READ, view: null };

const HD = { id: 4, name: "HD-1080p" };
const GONE = { id: 9, name: "HD Films" };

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
      state: {
        ...READ,
        view: qualityProfiles({ qualityProfiles: [], defaultQualityProfileId: null }),
      },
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

describe("a choice", () => {
  it("of the default asks for none, unless the default is what is stored", () => {
    expect(profileFor("", HD, VIEW)).toBeNull();
    expect(profileFor("", { id: 1, name: "Any" }, VIEW)).toEqual({ id: 1, name: "Any" });
  });

  it("of another carries what Whisparr calls it", () =>
    expect(profileFor("4", null, VIEW)).toEqual(HD));
});
