import { describe, expect, it } from "vitest";

import { COULD_NOT_REACH_WHISPARR, INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ } from "../common/ui/copy";
import { sceneReadRefusal } from "./sceneRefusalLogic";

describe("what a read's own refusal states", () => {
  it("states the read sentence for a refusal a read can answer", () => {
    expect(sceneReadRefusal("didNotReachWhisparr", null)).toBe(COULD_NOT_REACH_WHISPARR);
    expect(sceneReadRefusal("answerTooLargeToRead", null)).toBe(
      INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
    );
  });

  // A read changes nothing, so it cannot say that nothing was changed.
  it("does not speak of a change where Whisparr refused a read", () => {
    expect(sceneReadRefusal("instanceRefused", null)).toBe(
      "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
    );
  });

  it("states nothing for a healthy read, and for a refusal only a verb answers", () => {
    for (const kind of ["none", "instanceOffersNoRootFolder"] as const) {
      expect(sceneReadRefusal(kind, null), kind).toBeNull();
    }
  });
});
