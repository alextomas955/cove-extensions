import { describe, expect, it } from "vitest";

import type { EntityMonitoringView, RefusalKind, WhisparrEntityKind } from "../wire";
import { WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { monitoringView } from "../common/lib/testAnswers";
import type { MonitorActionRoute } from "./monitorActionsLogic";
import { controlNotice, type MonitorActionAnswer, type MonitorPress } from "./monitorPressLogic";
import type { Run } from "../common/lib/run";

function noticeOf(press: MonitorPress, about: Partial<Parameters<typeof controlNotice>[1]> = {}) {
  return controlNotice(press, {
    kind: "studio",
    view: null,
    menuReason: null,
    run: null,
    ...about,
  });
}

function noticeAfter(
  verb: Exclude<MonitorActionRoute, "quality-profile">,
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

  expect(noticeAfter("add-my-scenes", answer, { kind: "performer" })).toEqual({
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

  // Monitoring all scenes starts a job that links files, and no read shows whether it started. The
  // connection can drop after Whisparr takes the change and before Cove starts that job.
  it.each([
    ["scope", "futureScenes", "futureScenes", false],
    ["scope", "allScenes", "allScenes", true],
    ["scope", "futureScenes", "allScenes", true],
    ["monitor", "futureScenes", "futureScenes", true],
    ["monitor", "allScenes", "allScenes", true],
  ] as const)(
    "after %s at %s, over a studio monitored at %s, states a failure: %s",
    (verb, scope, now, states) => {
      const sentScope = { verb, scope, alreadyShown: false };
      const shown = { view: view({ kind: "studio", monitored: true, scope: now }) };
      const lost = { refusal: { kind: "didNotReachWhisparr" } } as const;

      expect(
        noticeOf({ kind: "unanswered", sent: sentScope, notTaken: false }, shown) !== null,
      ).toBe(states);
      expect(noticeOf({ kind: "answered", sent: sentScope, answer: lost }, shown) !== null).toBe(
        states,
      );
    },
  );
});

describe("what the control says about a run the last action started", () =>
  it.each([
    [
      { kind: "underWay", queued: true } as const,
      {
        mark: "busy",
        sentence:
          "The job waits for other jobs. Its result will be in Settings → Operations → Jobs.",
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
      { kind: "done", line: "3 files linked." } as const,
      { mark: "info", sentence: "3 files linked." },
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
    expect(noticeAfter("link-files", { refusal: { kind: "none" } }, { run })).toEqual(expected),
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

// The answer names the state before the job.
describe("what the control says about the job that monitors a performer's new releases", () => {
  const pressBefore = (before: { monitored: boolean; scope: "allScenes" | null }) =>
    ({
      kind: "answered",
      sent: { verb: "monitor", scope: "futureScenes", alreadyShown: false },
      answer: { refusal: { kind: "none" }, jobId: "job-1", ...before },
    }) as const;
  const allScenes = { monitored: true, scope: "allScenes" } as const;

  it.each([
    [
      allScenes,
      { kind: "underWay", queued: false } as const,
      "busy",
      "The job is running. Its result will be in Settings → Operations → Jobs.",
    ],
    [
      { monitored: false, scope: null },
      { kind: "underWay", queued: false } as const,
      "busy",
      "Whisparr reads the scenes of this performer first. New releases are monitored after that. The result will be in Settings → Operations → Jobs.",
    ],
    [
      allScenes,
      { kind: "nothingToDo", line: "Monitored: new releases." } as const,
      "done",
      "Monitored: new releases.",
    ],
    [
      allScenes,
      {
        kind: "stopped",
        cancelled: false,
        line: "Monitor new releases did not finish. Why.",
      } as const,
      "problem",
      "Monitor new releases did not finish. Why.",
    ],
  ])("where the performer was %o, a job that is %o", (before, run, mark, sentence) =>
    expect(noticeOf(pressBefore(before), { kind: "performer", run })).toEqual({ mark, sentence }),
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
      "Nothing was changed. Ultra-HD is no longer in Whisparr. Choose another quality profile.",
    ],
    [
      "instanceRefused",
      "problem",
      "Nothing was changed. Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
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
    ["studio", "scope", { monitored: true, scope: "allScenes" }, "Monitored: all scenes."],
    ["performer", "monitor", { monitored: true, scope: "allScenes" }, "Monitored: all scenes."],
    [
      "studio",
      "unmonitor",
      { present: true, monitored: false },
      "Whisparr stopped monitoring this studio.",
    ],
    ["performer", "search-all-monitored", {}, "Whisparr is searching for the monitored scenes."],
  ] as const)("states what a %s's %s left", (kind, verb, answer, sentence) =>
    expect(noticeAfter(verb, { refusal: { kind: "none" }, ...answer }, { kind })).toEqual({
      mark: "done",
      sentence,
    }),
  ));

it("does not say that Whisparr stopped monitoring an item it no longer has", () => {
  const answer = { refusal: { kind: "none" }, present: false, monitored: false } as const;

  expect(noticeAfter("unmonitor", answer)).toEqual({
    mark: "info",
    sentence: "This is no longer in Whisparr. Reload the page.",
  });
});

it("says that a scope change did not start monitoring a studio Whisparr no longer monitors", () =>
  expect(
    noticeAfter("scope", { refusal: { kind: "none" }, monitored: false, scope: null }),
  ).toEqual({
    mark: "problem",
    sentence: "Whisparr does not monitor this studio now. Select the row again to monitor it.",
  }));
