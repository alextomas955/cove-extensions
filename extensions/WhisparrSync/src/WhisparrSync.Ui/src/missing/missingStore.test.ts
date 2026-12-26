import { describe, expect, it } from "vitest";

import type { RunReport } from "../common/lib/runReport";
import { missingCard, missingPage } from "../common/lib/testAnswers";
import type { MissingSceneActionResult } from "../wire";
import { runOver } from "./missingRunLogic";
import { createMissingStore } from "./missingStore";

const STUDIO = { kind: "studio", coveId: 7 } as const;
const OTHER_STUDIO = { kind: "studio", coveId: 8 } as const;

const MONITORED: MissingSceneActionResult = {
  refusal: "none",
  state: "monitored",
  searchIsWithWhisparr: false,
  goneQualityProfile: null,
  libraryPath: null,
};
const SEARCHED = { ...MONITORED, searchIsWithWhisparr: true };

// One card, named after its page so one landing can be told apart from another.
const answerFor = (page: number) =>
  missingPage({ cards: [missingCard({ providerSceneId: `scene-on-page-${String(page)}` })] });

describe("createMissingStore", () => {
  it("resets what the presses claimed when a different entity mounts", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    store.landed(STUDIO, answerFor(1), 0);
    store.beginCardAction(STUDIO, "scene-on-page-1", "monitor");

    store.mounted(OTHER_STUDIO);

    expect(store.getSnapshot()).toEqual({
      cardActions: {},
      bulk: { kind: "atRest" },
      running: null,
      runReport: null,
      arrival: null,
    });
  });

  it("paints no press on a card the landed page does not carry", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    store.landed(STUDIO, answerFor(1), 0);

    store.beginCardAction(STUDIO, "scene-on-page-2", "monitor");

    expect(store.getSnapshot().cardActions).toEqual({});
  });

  it("notifies every subscriber and stops on unsubscribe", () => {
    const store = createMissingStore();
    let seen = 0;
    const stop = store.subscribe(() => {
      seen++;
    });

    store.mounted(STUDIO);
    expect(seen).toBe(1);

    stop();
    store.landed(STUDIO, answerFor(1), 0);
    expect(seen).toBe(1);
  });
});

describe("what the selection's own verb leaves behind", () => {
  it("holds an outcome and no collection of identifiers", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);

    store.beginBulk(STUDIO, runOver([]));
    store.bulkSettled(STUDIO, { kind: "started", jobId: "a-job" });

    const { bulk } = store.getSnapshot();
    expect(bulk).toEqual({ kind: "started", jobId: "a-job" });
  });

  it("states the refusal a press was answered with", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);

    store.bulkSettled(STUDIO, { kind: "refused", sentence: "Nothing was changed." });

    expect(store.getSnapshot().bulk).toEqual({ kind: "refused", sentence: "Nothing was changed." });
  });

  it("drops what the last press produced when the page under it changes", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    store.landed(STUDIO, answerFor(1), 0);
    store.bulkSettled(STUDIO, { kind: "refused", sentence: "Nothing was changed." });

    store.landed(STUDIO, answerFor(2), 0);

    expect(store.getSnapshot().bulk).toEqual({ kind: "atRest" });
  });

  // The press's own answer is what the pill holds until a read lands. After that the read is the
  // instance's own statement and the press's claim must not go on overriding it.
  it("lets a page that has landed replace the state the last press claimed", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    store.landed(STUDIO, answerFor(1), 0);

    const scene = "scene-on-page-1";
    store.cardActionSettled(STUDIO, scene, MONITORED);
    expect(store.getSnapshot().cardActions[scene].optimistic).toBe("monitored");

    store.landed(STUDIO, answerFor(1), 0);

    expect(store.getSnapshot().cardActions[scene].optimistic).toBeNull();
  });

  // A press still in flight has no read of its own yet, so the state it claimed is all the pill
  // has. A page landing underneath it must not blank the card mid-press.
  it("keeps what an unsettled press claimed when a page lands under it", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    store.landed(STUDIO, answerFor(1), 0);

    const scene = "scene-on-page-1";
    store.beginCardAction(STUDIO, scene, "monitor");

    store.landed(STUDIO, answerFor(1), 0);

    expect(store.getSnapshot().cardActions[scene].optimistic).toBe("monitored");
    expect(store.getSnapshot().cardActions[scene].inFlight).toBe("monitor");
  });

  it("draws an unmonitor press as unmonitored while it is in the air", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    store.landed(STUDIO, answerFor(1), 0);

    const scene = "scene-on-page-1";
    store.beginCardAction(STUDIO, scene, "unmonitor");

    expect(store.getSnapshot().cardActions[scene].optimistic).toBe("unmonitored");
  });

  // The pill would otherwise go back to a state that says Whisparr holds the scene, beside a line
  // saying it holds no entry for it.
  it("draws a search that found no entry as not added", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    store.landed(STUDIO, answerFor(1), 0);

    const scene = "scene-on-page-1";
    store.beginCardAction(STUDIO, scene, "search");
    store.cardActionSettled(STUDIO, scene, {
      ...MONITORED,
      refusal: "whisparrHasNoEntryForScene",
      state: "notAdded",
    });

    expect(store.getSnapshot().cardActions[scene].optimistic).toBe("notAdded");
  });

  it.each([
    [true, "taken"],
    [false, "notConfirmed"],
  ])(
    "says what became of a search until the next press on that card (%s)",
    (searchIsWithWhisparr, said) => {
      const store = createMissingStore();
      store.mounted(STUDIO);
      store.landed(STUDIO, answerFor(1), 0);

      const scene = "scene-on-page-1";
      store.beginCardAction(STUDIO, scene, "search");
      store.cardActionSettled(STUDIO, scene, { ...SEARCHED, searchIsWithWhisparr });
      store.landed(STUDIO, answerFor(1), 0);
      expect(store.getSnapshot().cardActions[scene].search).toBe(said);

      store.beginCardAction(STUDIO, scene, "monitor");
      expect(store.getSnapshot().cardActions[scene].search).toBeNull();
    },
  );

  it("stops saying Whisparr is searching once the card has a download", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    const page = answerFor(1);
    store.landed(STUDIO, page, 0);
    const [card] = page.cards;
    store.beginCardAction(STUDIO, card.providerSceneId, "search");
    store.cardActionSettled(STUDIO, card.providerSceneId, SEARCHED);

    store.landed(STUDIO, page, 1);
    expect(store.getSnapshot().cardActions[card.providerSceneId].search).toBe("taken");

    const download = { stage: "importBlocked" as const, percent: null };
    store.landed(STUDIO, { ...page, cards: [{ ...card, download }] }, 2);
    expect(store.getSnapshot().cardActions[card.providerSceneId].search).toBeNull();
  });

  it("confirms no search for a Monitor that took", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    store.landed(STUDIO, answerFor(1), 0);

    const scene = "scene-on-page-1";
    store.beginCardAction(STUDIO, scene, "monitor");
    store.cardActionSettled(STUDIO, scene, MONITORED);

    expect(store.getSnapshot().cardActions[scene].search).toBeNull();
  });

  it("ignores an answer for an entity the reader has already left", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    store.mounted(OTHER_STUDIO);

    store.bulkSettled(STUDIO, { kind: "started", jobId: "a-job" });

    expect(store.getSnapshot().bulk).toEqual({ kind: "atRest" });
  });
});

// Two presses in a row is the ordinary way to reach this: the first run goes on marking while the
// reader ticks a second selection and presses again.
describe("a completion while a second run is still going", () => {
  const startRun = (store: ReturnType<typeof createMissingStore>, jobId: string) => {
    store.beginBulk(STUDIO, runOver([`scene-for-${jobId}`]));
    store.bulkSettled(STUDIO, { kind: "started", jobId });
  };

  it("leaves the second run under way when the first one ends", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    startRun(store, "job-1");
    startRun(store, "job-2");

    store.runEnded(STUDIO, "job-1", null);

    expect(store.getSnapshot().running).toMatchObject({
      jobId: "job-2",
      providerSceneIds: ["scene-for-job-2"],
    });
  });

  it("puts the selection back at rest when the run being held ends", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    startRun(store, "job-1");
    startRun(store, "job-2");

    store.runEnded(STUDIO, "job-1", null);
    store.runEnded(STUDIO, "job-2", null);

    expect(store.getSnapshot().running).toBeNull();
    expect(store.getSnapshot().bulk).toEqual({ kind: "atRest" });
  });

  it("changes nothing on a completion naming a job it is not holding", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    startRun(store, "job-1");
    const before = store.getSnapshot();

    store.runEnded(STUDIO, "a-job-this-browser-never-started", null);

    expect(store.getSnapshot()).toBe(before);
  });
});

// The end of a run reads the page again, and every landed read puts the selection back at rest.
describe("what an ended run reported", () => {
  const REPORT: RunReport = { tone: "problem", line: "1 scene monitored, 2 refused by Whisparr." };

  it("outlasts the read the run's end sets off", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    store.beginBulk(STUDIO, runOver(["scene-on-page-1"]));
    store.bulkSettled(STUDIO, { kind: "started", jobId: "job-1" });

    store.runEnded(STUDIO, "job-1", REPORT);
    store.landed(STUDIO, answerFor(1), 0);

    expect(store.getSnapshot().runReport).toEqual(REPORT);
  });

  it("is dropped when the next run starts", () => {
    const store = createMissingStore();
    store.mounted(STUDIO);
    store.beginBulk(STUDIO, runOver(["scene-on-page-1"]));
    store.bulkSettled(STUDIO, { kind: "started", jobId: "job-1" });
    store.runEnded(STUDIO, "job-1", REPORT);

    store.beginBulk(STUDIO, runOver(["scene-on-page-1"]));

    expect(store.getSnapshot().runReport).toBeNull();
  });
});
