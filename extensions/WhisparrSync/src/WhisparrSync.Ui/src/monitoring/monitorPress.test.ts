import { describe, expect, it } from "vitest";

import type { EntityMonitoringView, RefusalKind, WhisparrEntityKind } from "../wire";
import { WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { monitoringView } from "../common/lib/testAnswers";
import {
  controlNotice,
  type MonitorActionAnswer,
  type MonitorPress,
  type PlainActionRoute,
} from "./monitorPress";
import type { Run } from "../common/lib/run";

function noticeOf(press: MonitorPress, about: Partial<Parameters<typeof controlNotice>[1]> = {}) {
  return controlNotice(press, {
    kind: "studio",
    view: null,
    menuReason: null,
    run: null,
    canResume: true,
    ...about,
  });
}

function noticeAfter(
  verb: PlainActionRoute,
  answer: MonitorActionAnswer,
  about: { run?: Run; kind?: WhisparrEntityKind } = {},
) {
  return noticeOf(
    { kind: "answered", sent: { verb, scope: null, alreadyShown: false }, answer },
    about,
  );
}

// Whisparr has every entity it monitors.
function view(
  over: Partial<EntityMonitoringView> & { kind: WhisparrEntityKind },
): EntityMonitoringView {
  return { ...monitoringView({ present: over.monitored === true }), ...over };
}

it("states a refused action as a problem, against the entity the action was for", () => {
  const answer = { refusal: { kind: "callerMayNotReachThisEntity" } } as const;

  expect(noticeAfter("sync-scenes", answer, { kind: "performer" })).toEqual({
    mark: "problem",
    sentence: "Your Cove account does not have access to this performer. Nothing was changed.",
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
    const press = { kind: "unanswered", sent, notTaken: false } as const;
    const lost = {
      kind: "answered",
      sent,
      answer: { refusal: { kind: "didNotReachWhisparr" } },
    } as const;
    const unfinished = {
      mark: "problem",
      sentence: "Cove could not finish the change. Try again.",
    };
    const shown = view({ kind: "studio", present: true });

    expect(noticeOf(press, { view: shown })).toBeNull();
    expect(noticeOf(lost, { view: shown })).toBeNull();
    expect(noticeOf(press, { view: view({ kind: "studio", monitored: true }) })).toEqual(
      unfinished,
    );
    expect(
      noticeOf(
        { kind: "unanswered", sent: { ...sent, alreadyShown: true }, notTaken: false },
        { view: shown },
      ),
    ).toEqual(unfinished);
  });

  // Monitor also starts a job that links files, and no read shows whether it started. The connection
  // can drop after Whisparr takes the change and before Cove starts that job.
  it.each(["futureScenes", "allScenes"] as const)(
    "is a failure after monitor at %s, also where the read shows that scope",
    (scope) => {
      const asked = { verb: "monitor", scope, alreadyShown: false } as const;
      const shown = { view: view({ kind: "studio", monitored: true, scope }) };
      const lost = { refusal: { kind: "didNotReachWhisparr" } } as const;

      expect(noticeOf({ kind: "unanswered", sent: asked, notTaken: false }, shown)).not.toBeNull();
      expect(noticeOf({ kind: "answered", sent: asked, answer: lost }, shown)).not.toBeNull();
    },
  );
});

describe("what the control says about a run the last action started", () =>
  it.each([
    [
      { kind: "underWay", queued: true } as const,
      {
        mark: "busy",
        sentence: "Waiting for other jobs. The result will be in Settings → Operations → Jobs.",
      },
    ],
    [
      { kind: "underWay", queued: false } as const,
      {
        mark: "busy",
        sentence: "The job is running. Its result will be in Settings → Operations → Jobs.",
      },
    ],
    [
      {
        kind: "underWay",
        queued: false,
        part: { line: "Adding scenes, 40 of 128.", figures: "40 of 128" },
      } as const,
      {
        mark: "busy",
        sentence: "Adding scenes, 40 of 128. You can leave this page.",
        figures: "40 of 128",
      },
    ],
    [
      { kind: "done", line: "3 scenes added, 3 files linked." } as const,
      { mark: "done", sentence: "3 scenes added, 3 files linked." },
    ],
    [
      { kind: "nothingToDo", line: "3 scenes added, 3 files linked." } as const,
      { mark: "info", sentence: "3 scenes added, 3 files linked." },
    ],
    [
      { kind: "partly", failed: true, line: "3 files linked, 1 not imported." } as const,
      { mark: "problem", sentence: "3 files linked, 1 not imported." },
    ],
    [
      { kind: "stopped", cancelled: false, line: "No files were linked." } as const,
      { mark: "problem", sentence: "No files were linked." },
    ],
  ])("states %o as its own line", (run, expected) =>
    expect(noticeAfter("sync-scenes", { refusal: { kind: "none" } }, { run })).toEqual(expected),
  ));

describe("what the control says about a change that started a run", () => {
  const changed = { refusal: { kind: "none" }, monitored: true, scope: "allScenes" } as const;

  it.each([
    [
      { kind: "underWay", queued: false } as const,
      { mark: "done", sentence: "Monitored: all scenes." },
    ],
    [
      { kind: "done", line: "2 files linked." } as const,
      { mark: "done", sentence: "Monitored: all scenes." },
    ],
    [
      { kind: "partly", failed: true, line: "No files were linked." } as const,
      { mark: "problem", sentence: "No files were linked." },
    ],
    [
      { kind: "stopped", cancelled: false, line: "Whisparr stopped answering." } as const,
      { mark: "problem", sentence: "Whisparr stopped answering." },
    ],
  ])("over the run %o", (run, expected) =>
    expect(noticeAfter("monitor", changed, { run })).toEqual(expected),
  );
});

describe("what the control says about a change of the quality profile", () => {
  const sent = {
    verb: "quality-profile",
    scope: null,
    profile: { id: 5, name: "Ultra-HD" },
    alreadyShown: false,
  } as const;

  it.each<[RefusalKind, "done" | "problem", string]>([
    ["none", "done", "Quality profile: Ultra-HD. Used for scenes Whisparr adds from now on."],
    [
      "chosenQualityProfileGone",
      "problem",
      'The quality profile "Ultra-HD" is no longer in Whisparr, so nothing was changed. Choose another one.',
    ],
    [
      "instanceRefused",
      "problem",
      "Whisparr refused the change, so nothing was changed. The reason is in Whisparr's System → Log Files.",
    ],
    ["instanceHoldsNoSuchEntity", "problem", "This is no longer in Whisparr. Reload the page."],
  ])("after an answer of %s", (kind, mark, sentence) =>
    expect(noticeOf({ kind: "answered", sent, answer: { refusal: { kind } } })).toEqual({
      mark,
      sentence,
    }),
  );

  it("is a failure after no answer, unless the read shows the profile", () => {
    const press = { kind: "unanswered", sent, notTaken: false } as const;

    expect(noticeOf(press, { view: monitoringView({ qualityProfileId: 5 }) })).toBeNull();
    expect(noticeOf(press, { view: monitoringView({ qualityProfileId: 4 }) })).toEqual({
      mark: "problem",
      sentence: "Cove could not finish the change. Try again.",
    });
  });
});

describe("what the control says about a change that started no run", () =>
  it.each([
    ["studio", "monitor", { monitored: true, scope: "futureScenes" }, "Monitored: new releases."],
    ["performer", "monitor", { monitored: true, scope: "allScenes" }, "Monitored: all scenes."],
    [
      "studio",
      "unmonitor",
      { present: true, monitored: false },
      "Unmonitored. Scenes already monitored can still download.",
    ],
    ["performer", "search-all-monitored", {}, "Whisparr is searching for the monitored scenes."],
  ] as const)("states what a %s's %s left", (kind, verb, answer, sentence) =>
    expect(noticeAfter(verb, { refusal: { kind: "none" }, ...answer }, { kind })).toEqual({
      mark: "done",
      sentence,
    }),
  ));

it("does not say that an item Whisparr no longer has is unmonitored", () => {
  const answer = { refusal: { kind: "none" }, present: false, monitored: false } as const;

  expect(noticeAfter("unmonitor", answer)).toEqual({
    mark: "info",
    sentence: "This is no longer in Whisparr. Reload the page.",
  });
});
