import { describe, expect, it } from "vitest";

import type { RefusalKind } from "../../wire";
import { membersOf } from "./membersOf";
import { describeRefusal } from "./refusal";

// For a studio whose answer named no source.
const EXPECTED_NOTICE: Record<RefusalKind, string | null> = {
  none: null,
  notConfigured: "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
  callerMayNotReachThisEntity:
    "Your Cove account does not have access to this studio. Nothing was changed.",
  noIdentityInThisNamespace:
    'This studio has no ID from the metadata source Whisparr uses. Add it under "Remote IDs" in the studio\'s Edit dialog.',
  severalIdentitiesInThisNamespace:
    'This studio has IDs from the metadata source Whisparr uses that disagree. Remove the wrong ones under "Remote IDs" in the studio\'s Edit dialog.',
  noQualityProfile: "Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.",
  noRootFolder: "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.",
  noAgreedRootForThisEntity:
    'Cove does not know this folder\'s path in Whisparr. Enter it under "Library paths" in Settings → Extensions → Whisparr Sync.',
  noRootFolderInThisLibraryPath:
    "Whisparr has no root folder for /archive. Add one in Whisparr's Settings → Media Management.",
  chosenQualityProfileGone:
    "Any 1080p is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.",
  didNotReachWhisparr: "Cove could not reach Whisparr. Check that Whisparr is running.",
  instanceRefused: "Whisparr refused the change. The reason is in Whisparr's System → Log Files.",
  answerTooLargeToRead: "Whisparr's answer is too large for Cove to read.",
  metadataSourceNotRead: "Cove could not read which metadata source Whisparr uses.",
  instanceHoldsNoSuchEntity: "This is no longer in Whisparr. Reload the page.",
  instanceDidNotReportTheChange: "Cove could not confirm the change in Whisparr. Reload the page.",
  // The read that follows every action puts the state that these name on the page.
  whisparrHasNoEntryForScene: null,
  whisparrAlreadyHoldsThisScene: null,
  whisparrIsNotMonitoringThisScene: null,
  sceneIsExcluded: null,
  sceneIsNotExcluded: null,
  sceneIsAlreadyExcluded: null,
  sceneIsAlreadyInThatState: null,
  // Only the job of a selection is answered these.
  whisparrHasNoFileForScene: null,
  fileIsAtTheWantedQuality: null,
  qualityProfileAllowsNoUpgrades: null,
  // The card that is answered this words it, because it names the video.
  libraryMayHaveScene: null,
  startDateHasNoTag:
    'Cove could not fill in the tag names that Monitor new releases needs. In Whisparr\'s Settings → General, enter one under "Exclude Studio\'s after date Scenes Tag" and one under "Exclude Performer\'s after date Scenes Tag", then try again.',
  downloadsPaused: null,
  videoIsMovie: "This video is a movie. Reload the page.",
};

const REFUSED_READ =
  "Whisparr refused the request. The reason is in Whisparr's System → Log Files.";

// A read changed nothing, so the sentences that speak of a change read differently.
const EXPECTED_READ_NOTICE: Record<RefusalKind, string | null> = {
  ...EXPECTED_NOTICE,
  callerMayNotReachThisEntity: "Your Cove account does not have access to this studio.",
  instanceRefused: REFUSED_READ,
};

const ABOUT_THE_VIDEO = {
  noIdentityInThisNamespace:
    'This video has no ID from the metadata source Whisparr uses. Add it under "Remote IDs" on the video\'s Edit tab.',
  severalIdentitiesInThisNamespace:
    'This video has IDs from the metadata source Whisparr uses that disagree. Remove the wrong ones under "Remote IDs" on the video\'s Edit tab.',
} as const;

const EXPECTED_SCENE_NOTICE: Record<RefusalKind, string | null> = {
  ...EXPECTED_NOTICE,
  ...ABOUT_THE_VIDEO,
  callerMayNotReachThisEntity:
    "Your Cove account does not have access to this scene. Nothing was changed.",
  didNotReachWhisparr: "Cove could not finish the change. Try again.",
  instanceRefused:
    "Whisparr refused the change. Nothing was changed. The reason is in Whisparr's System → Log Files.",
};

const EXPECTED_SCENE_READ_NOTICE: Record<RefusalKind, string | null> = {
  ...EXPECTED_NOTICE,
  ...ABOUT_THE_VIDEO,
  callerMayNotReachThisEntity: "Your Cove account does not have access to this scene.",
  instanceRefused: REFUSED_READ,
};

const KINDS = membersOf(EXPECTED_NOTICE);

describe("what a refusal states", () => {
  it.each(KINDS)("gives %s its own sentence after an action and after a read", (kind) => {
    const refusal = { kind, goneQualityProfile: "Any 1080p", libraryPath: "/archive" };
    const studio = { kind: "studio", source: null } as const;
    const scene = { kind: "scene", source: null } as const;

    expect(describeRefusal(refusal, studio, "action")).toBe(EXPECTED_NOTICE[kind]);
    expect(describeRefusal(refusal, studio, "read")).toBe(EXPECTED_READ_NOTICE[kind]);
    expect(describeRefusal(refusal, scene, "action")).toBe(EXPECTED_SCENE_NOTICE[kind]);
    expect(describeRefusal(refusal, scene, "read")).toBe(EXPECTED_SCENE_READ_NOTICE[kind]);
  });

  it.each([
    [
      "performer",
      "thePornDb",
      "noIdentityInThisNamespace",
      'This performer has no ThePornDB ID. Whisparr finds performers only by ThePornDB ID. Add it under "Remote IDs" in the performer\'s Edit dialog.',
    ],
    [
      "performer",
      "thePornDb",
      "severalIdentitiesInThisNamespace",
      'This performer has more than one ThePornDB ID. Remove the wrong ones under "Remote IDs" in the performer\'s Edit dialog.',
    ],
    [
      "performer",
      "thePornDb",
      "callerMayNotReachThisEntity",
      "Your Cove account does not have access to this performer.",
    ],
    [
      "scene",
      "stashDb",
      "noIdentityInThisNamespace",
      'This video has no StashDB ID. Whisparr finds scenes only by StashDB ID. Add it under "Remote IDs" on the video\'s Edit tab.',
    ],
    [
      "scene",
      "stashDb",
      "severalIdentitiesInThisNamespace",
      'This video has more than one StashDB ID. Remove the wrong ones under "Remote IDs" on the video\'s Edit tab.',
    ],
  ] as const)(
    "is stated against the %s and the source its answer named, %s, for %s",
    (entity, source, kind, sentence) =>
      expect(describeRefusal({ kind }, { kind: entity, source }, "read")).toBe(sentence),
  );
});
