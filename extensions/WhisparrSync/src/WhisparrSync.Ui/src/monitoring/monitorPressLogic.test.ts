import { describe, expect, it } from "vitest";

import type { EntityMonitoringView, MonitorRefusalKind } from "../wire";
import { WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { monitoringView } from "../common/lib/testAnswers";
import { membersOf } from "../common/lib/totalTableLogic";
import { type MonitorActionRoute, type SelectableKind } from "./monitorMenuLogic";
import { controlNotice, type MonitorActionAnswer, type MonitorPress } from "./monitorPressLogic";
import type { FollowedRun } from "../common/lib/runReport";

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

const MONITOR_REFUSAL_KINDS = membersOf(EXPECTED_NOTICE);

/** What the control states of `press`, by default for a studio with no read behind it. */
function noticeOf(press: MonitorPress, about: Partial<Parameters<typeof controlNotice>[1]> = {}) {
  return controlNotice(press, {
    kind: "studio",
    view: null,
    menuReason: null,
    run: null,
    ...about,
  });
}

/** What it states once the server answered a press on `verb`. */
function noticeAfter(
  verb: MonitorActionRoute,
  answer: MonitorActionAnswer,
  about: { run?: FollowedRun; kind?: SelectableKind } = {},
) {
  return noticeOf(
    { kind: "answered", sent: { verb, scope: null, alreadyShown: false }, answer },
    about,
  );
}

// An entity Whisparr monitors is one it holds, so a monitored view is held unless a test says not.
function view(
  over: Partial<EntityMonitoringView> & { kind: SelectableKind },
): EntityMonitoringView & { kind: SelectableKind } {
  return { ...monitoringView({ present: over.monitored === true }), ...over };
}

describe("what an action refusal states", () => {
  it("gives every refused action its sentence, stated against the entity the action was for", () => {
    for (const refusal of MONITOR_REFUSAL_KINDS.filter((one) => one !== "none")) {
      const answer = { refusal, goneQualityProfile: "Any 1080p", libraryPath: "/archive" };
      expect(noticeAfter("add-all-missing", answer), refusal).toEqual({
        mark: "problem",
        sentence: EXPECTED_NOTICE[refusal],
      });
    }
  });
});

describe("what a press that brought no answer states", () => {
  const sent = { verb: "unmonitor", scope: null, alreadyShown: false } as const;

  it("is nothing before a press, and a wait while one is on its way", () => {
    expect(noticeOf({ kind: "atRest" })).toBeNull();
    expect(noticeOf({ kind: "inFlight", sent })).toEqual({
      mark: "busy",
      sentence: WAITING_FOR_WHISPARR,
    });
  });

  // Cove did not take it, so the reading behind the menu says why.
  it.each([
    ["problem", "problem"],
    ["permission", "problem"],
    ["busy", "busy"],
  ] as const)("is the menu's own reason, a %s, where Cove refused it", (kind, mark) => {
    const press = { kind: "refused", sent, by: "setup" } as const;

    expect(noticeOf(press, { menuReason: { kind, sentence: "Why." } })).toEqual({
      mark,
      sentence: "Why.",
    });
    expect(noticeOf(press)).toBeNull();
  });

  it("is that the change did not finish, unless the read shows it made in full", () => {
    const press = { kind: "unanswered", sent } as const;
    const unfinished = {
      mark: "problem",
      sentence: "Cove could not finish the change. Try again.",
    };
    const shown = view({ kind: "studio", present: true });

    expect(noticeOf(press, { view: shown })).toBeNull();
    expect(noticeOf(press, { view: view({ kind: "studio", monitored: true }) })).toEqual(
      unfinished,
    );
    expect(
      noticeOf({ kind: "unanswered", sent: { ...sent, alreadyShown: true } }, { view: shown }),
    ).toEqual(unfinished);
  });
});

describe("what the control says about a run the last action started", () => {
  it.each([
    [
      { state: "pending" } as const,
      {
        mark: "busy",
        sentence:
          "The job waits for other jobs. Its result will be in Settings → Operations → Jobs.",
      },
    ],
    [
      { state: "running" } as const,
      {
        mark: "busy",
        sentence: "The job is running. Its result will be in Settings → Operations → Jobs.",
      },
    ],
    [
      { state: "ended", tone: "info", line: "3 files linked." } as const,
      { mark: "info", sentence: "3 files linked." },
    ],
    [
      { state: "ended", tone: "problem", line: "3 files linked, 1 not imported." } as const,
      { mark: "problem", sentence: "3 files linked, 1 not imported." },
    ],
    [
      { state: "ended", tone: "failed", line: "No files were linked." } as const,
      { mark: "problem", sentence: "No files were linked." },
    ],
  ])("states %o as its own line", (run, expected) => {
    expect(noticeAfter("reflect-owned", { refusal: "none" }, { run })).toEqual(expected);
  });
});

describe("what the control says about a change that started no run", () => {
  it.each([
    ["studio", "monitor", { monitored: true, scope: "futureScenes" }, "Monitored: new releases."],
    ["studio", "scope", { monitored: true, scope: "allScenes" }, "Monitored: all scenes."],
    // A performer has no narrower scope, so its answer names none.
    ["performer", "monitor", { monitored: true, scope: null }, "Monitored: all scenes."],
    [
      "studio",
      "unmonitor",
      { present: true, monitored: false },
      "Whisparr stopped monitoring this studio.",
    ],
    ["performer", "search-all-monitored", {}, "Whisparr is searching for the monitored scenes."],
  ] as const)("states what a %s's %s left", (kind, verb, answer, sentence) => {
    expect(noticeAfter(verb, { refusal: "none", ...answer }, { kind })).toEqual({
      mark: "done",
      sentence,
    });
  });
});

it("does not say that Whisparr stopped monitoring an item it no longer has", () => {
  const answer = { refusal: "none", present: false, monitored: false } as const;

  expect(noticeAfter("unmonitor", answer)).toEqual({
    mark: "info",
    sentence: "This is no longer in Whisparr. Reload the page.",
  });
});

it("says that a scope change did not start monitoring a studio Whisparr no longer monitors", () => {
  expect(noticeAfter("scope", { refusal: "none", monitored: false, scope: null })).toEqual({
    mark: "problem",
    sentence: "Whisparr does not monitor this studio now. Select the row again to monitor it.",
  });
});
