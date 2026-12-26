import { describe, expect, it } from "vitest";

import type { MonitorRefusalKind } from "../wire";
import { membersOf } from "../common/lib/totalTableLogic";
import { describeMonitorRefusal } from "./monitorRefusalLogic";

// What each kind states about a studio whose answer named no source, after an action, transcribed
// by hand from the copy table. Importing the constants would make this table agree with the record
// under test.
//
// Typed over the wire union, so a kind added to the enum fails the build here.
const EXPECTED_NOTICE: Record<MonitorRefusalKind, string | null> = {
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
  answerTooLargeToRead: "Whisparr's answer is too large for Cove to read. Reload the page.",
  metadataSourceNotRead: "Cove could not read which metadata source Whisparr uses.",
  instanceHoldsNoSuchEntity: "This is no longer in Whisparr. Reload the page.",
  instanceDidNotReportTheChange:
    "Whisparr accepted the change but does not show it yet. Reload the page.",
};

// A read changed nothing, so the sentences that speak of a change read differently.
const EXPECTED_READ_NOTICE: Record<MonitorRefusalKind, string | null> = {
  ...EXPECTED_NOTICE,
  callerMayNotReachThisEntity: "Your Cove account does not have access to this studio.",
  instanceRefused: "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
};

const KINDS = membersOf(EXPECTED_NOTICE);

describe("what a refusal states", () => {
  // A studio whose answer named no source. The next test pins the sentences that name one.
  it.each(KINDS)("gives %s its own sentence after an action and after a read", (refusal) => {
    const answer = { refusal, goneQualityProfile: "Any 1080p", libraryPath: "/archive" };
    const about = { kind: "studio", source: null } as const;

    expect(describeMonitorRefusal(answer, about, "action")).toBe(EXPECTED_NOTICE[refusal]);
    expect(describeMonitorRefusal(answer, about, "read")).toBe(EXPECTED_READ_NOTICE[refusal]);
  });

  it.each([
    [
      "noIdentityInThisNamespace",
      'This performer has no ThePornDB ID. Whisparr finds performers only by ThePornDB ID. Add it under "Remote IDs" in the performer\'s Edit dialog.',
    ],
    [
      "severalIdentitiesInThisNamespace",
      'This performer has more than one ThePornDB ID. Remove the wrong ones under "Remote IDs" in the performer\'s Edit dialog.',
    ],
    ["callerMayNotReachThisEntity", "Your Cove account does not have access to this performer."],
  ] as const)(
    "states %s against the entity and the source its answer named",
    (refusal, sentence) => {
      const about = { kind: "performer", source: "thePornDb" } as const;

      expect(describeMonitorRefusal({ refusal }, about, "read")).toBe(sentence);
    },
  );
});
