import { describe, expect, it } from "vitest";

import type { EntityMonitoringView, WhisparrEntityKind } from "../wire";
import { WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { monitoringView } from "../common/lib/testAnswers";
import type { MonitorActionRoute } from "./monitorActionsLogic";
import { controlNotice, type MonitorActionAnswer, type MonitorPress } from "./monitorPressLogic";
import type { Run } from "../common/lib/run";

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
  about: { run?: Run; kind?: WhisparrEntityKind } = {},
) {
  return noticeOf(
    { kind: "answered", sent: { verb, scope: null, alreadyShown: false }, answer },
    about,
  );
}

// An entity Whisparr monitors is one it holds, so a monitored view is held unless a test says not.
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

describe("what the control says about a run the last action started", () => {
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
  ])("states %o as its own line", (run, expected) => {
    expect(noticeAfter("link-files", { refusal: { kind: "none" } }, { run })).toEqual(expected);
  });
});

// The change and the job it starts have one line between them: the change until the job fails.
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
  ])("over the run %o", (run, expected) => {
    expect(noticeAfter("monitor", changed, { run })).toEqual(expected);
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
    expect(noticeAfter(verb, { refusal: { kind: "none" }, ...answer }, { kind })).toEqual({
      mark: "done",
      sentence,
    });
  });
});

it("does not say that Whisparr stopped monitoring an item it no longer has", () => {
  const answer = { refusal: { kind: "none" }, present: false, monitored: false } as const;

  expect(noticeAfter("unmonitor", answer)).toEqual({
    mark: "info",
    sentence: "This is no longer in Whisparr. Reload the page.",
  });
});

it("says that a scope change did not start monitoring a studio Whisparr no longer monitors", () => {
  expect(
    noticeAfter("scope", { refusal: { kind: "none" }, monitored: false, scope: null }),
  ).toEqual({
    mark: "problem",
    sentence: "Whisparr does not monitor this studio now. Select the row again to monitor it.",
  });
});
