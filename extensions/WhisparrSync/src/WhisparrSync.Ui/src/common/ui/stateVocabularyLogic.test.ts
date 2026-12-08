import { describe, expect, it } from "vitest";

import { deriveState, type EntityStateInput } from "./stateVocabularyLogic";

const PRESENT_AND_MONITORED: EntityStateInput = {
  excluded: false,
  present: true,
  monitored: true,
};

describe("deriving a state", () => {
  it("reads an excluded entity as excluded even when it is also absent", () => {
    expect(deriveState({ excluded: true, present: false, monitored: null })).toBe("excluded");
  });

  it("reads an excluded entity as excluded even when Whisparr monitors it", () => {
    expect(deriveState({ excluded: true, present: true, monitored: true })).toBe("excluded");
  });

  it("reads an absent entity as not added", () => {
    expect(deriveState({ excluded: false, present: false, monitored: null })).toBe("notAdded");
  });

  it("claims nothing when presence or the flag could not be established", () => {
    expect(deriveState({ excluded: false, present: null, monitored: null })).toBe("statusUnknown");
    expect(deriveState({ excluded: false, present: true, monitored: null })).toBe("statusUnknown");
  });

  it("reads the monitored flag as the axis", () => {
    expect(deriveState(PRESENT_AND_MONITORED)).toBe("monitored");
    expect(deriveState({ excluded: false, present: true, monitored: false })).toBe("unmonitored");
  });
});
