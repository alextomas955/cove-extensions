import { describe, expect, it } from "vitest";

import type { SceneRefusalKind } from "../wire";
import {
  callerMayNotReach,
  callerMayNotRead,
  CHANGE_DID_NOT_FINISH,
  CHOSEN_QUALITY_PROFILE_GONE,
  COULD_NOT_REACH_WHISPARR,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_INSTANCE_CONNECTED,
  NO_ROOT_FOLDER_FOR_THE_PATH,
} from "../common/ui/copy";
import { membersOf } from "../common/lib/totalTableLogic";
import { sceneReadRefusal, verbRefusal } from "./sceneRefusalLogic";

describe("what a refusal states", () => {
  type NamesASource = "noIdentityInThisNamespace" | "severalIdentitiesInThisNamespace";

  // After a read, and after a verb. A read changes nothing, so it cannot speak of a change, and it
  // states nothing for a refusal only a verb answers. The read that follows every verb puts the
  // state that the last kinds name on the tab.
  const STATED: Record<
    Exclude<SceneRefusalKind, NamesASource>,
    readonly [string | null, string | null]
  > = {
    none: [null, null],
    noInstanceConnected: [NO_INSTANCE_CONNECTED, NO_INSTANCE_CONNECTED],
    callerMayNotReachThisScene: [callerMayNotRead("scene"), callerMayNotReach("scene")],
    didNotReachWhisparr: [COULD_NOT_REACH_WHISPARR, CHANGE_DID_NOT_FINISH],
    instanceRefused: [
      "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
      INSTANCE_REFUSED,
    ],
    answerTooLargeToRead: [
      INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
      INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
    ],
    instanceOffersNoQualityProfile: [null, INSTANCE_OFFERS_NO_QUALITY_PROFILE],
    instanceOffersNoRootFolder: [null, INSTANCE_OFFERS_NO_ROOT_FOLDER],
    noAgreedRootForThisEntity: [null, NO_AGREED_ROOT_FOR_THIS_ENTITY],
    noRootFolderInThisLibraryPath: [null, NO_ROOT_FOLDER_FOR_THE_PATH],
    chosenQualityProfileGone: [null, CHOSEN_QUALITY_PROFILE_GONE],
    whisparrHasNoEntryForScene: [null, null],
    whisparrAlreadyHoldsThisScene: [null, null],
    whisparrIsNotMonitoringThisScene: [null, null],
    sceneIsExcluded: [null, null],
    sceneIsNotExcluded: [null, null],
    sceneIsAlreadyExcluded: [null, null],
    sceneIsAlreadyInThatState: [null, null],
  };

  it.each(membersOf(STATED))("for %s", (refusal) => {
    const [afterARead, afterAVerb] = STATED[refusal];
    expect(sceneReadRefusal(refusal, null)).toBe(afterARead);
    expect(verbRefusal(refusal, null)).toBe(afterAVerb);
  });

  it.each([
    [
      "noIdentityInThisNamespace",
      'This video has no StashDB ID. Whisparr finds scenes only by StashDB ID. Add it under "Remote IDs" on the video\'s Edit tab.',
    ],
    [
      "severalIdentitiesInThisNamespace",
      'This video has more than one StashDB ID. Remove the wrong ones under "Remote IDs" on the video\'s Edit tab.',
    ],
  ] as const)("for %s, against the source its answer named", (refusal, sentence) => {
    expect(sceneReadRefusal(refusal, "stashDb")).toBe(sentence);
    expect(verbRefusal(refusal, "stashDb")).toBe(sentence);
  });
});
