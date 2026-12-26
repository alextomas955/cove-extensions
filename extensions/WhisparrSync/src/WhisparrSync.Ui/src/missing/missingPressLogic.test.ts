import { expect, test } from "vitest";

import { missingCard, missingPage } from "../common/lib/testAnswers";
import type { MissingBulkVerb, MissingSceneActionResult, SceneDownload } from "../wire";
import type { CardPress } from "./missingCardLogic";
import { afterEvent, NO_PRESSES, type MissingEvent } from "./missingPressLogic";
import type { MissingRun, RunPress } from "./missingRunLogic";

const SCENE = "scene-a";

const RUN: MissingRun = { kind: "scenes", verb: "monitor", providerSceneIds: [SCENE] };

function landed(providerSceneId = SCENE, download: SceneDownload | null = null): MissingEvent {
  const page = missingPage({ cards: [missingCard({ providerSceneId, download })] });
  return { type: "landed", page, readAt: 0 };
}

function cardPress(press: CardPress["press"]): MissingEvent {
  return { type: "cardPress", providerSceneId: SCENE, press };
}

function answered(
  sent: MissingBulkVerb,
  over: Partial<MissingSceneActionResult> = {},
): CardPress["press"] {
  return {
    kind: "answered",
    sent,
    answer: {
      state: "monitored",
      refusal: "none",
      searchIsWithWhisparr: true,
      goneQualityProfile: null,
      libraryPath: null,
      ...over,
    },
  };
}

const after = (...events: MissingEvent[]) => events.reduce(afterEvent, NO_PRESSES);

const MONITOR_SENT = cardPress({ kind: "inFlight", sent: "monitor" });
const SEARCH_SENT = cardPress({ kind: "inFlight", sent: "search" });

test("a card's press that waits is as it was after a page lands", () => {
  expect(after(MONITOR_SENT, landed()).cards.get(SCENE)).toEqual({
    press: { kind: "inFlight", sent: "monitor" },
    readSince: false,
  });
});

test("a page that lands after a press was answered is known to be read since", () => {
  const press = answered("monitor");
  expect(after(MONITOR_SENT, cardPress(press)).cards.get(SCENE)).toEqual({
    press,
    readSince: false,
  });
  expect(after(MONITOR_SENT, cardPress(press), landed()).cards.get(SCENE)).toEqual({
    press,
    readSince: true,
  });
});

const REFUSED = cardPress(answered("monitor", { refusal: "instanceRefused" }));

test.each<[string, MissingEvent[]]>([
  ["the reader is back on its page", [landed("scene-b"), landed(), REFUSED]],
  ["the reader is on another page", [landed("scene-b"), REFUSED, landed()]],
])("a press answered while %s is still told on its card", (_, events) => {
  expect(after(MONITOR_SENT, ...events).cards.get(SCENE)?.press).toEqual(
    answered("monitor", { refusal: "instanceRefused" }),
  );
});

test("an answered press is forgotten once its card leaves the page", () => {
  expect(after(MONITOR_SENT, REFUSED, landed("scene-b")).cards.size).toBe(0);
});

const IMPORT_BLOCKED: SceneDownload = { stage: "importBlocked", percent: null };

test.each<[string, CardPress["press"], boolean]>([
  ["a search Whisparr took is dropped", answered("search"), false],
  ["a refused search stays", answered("search", { refusal: "whisparrHasNoEntryForScene" }), true],
  ["any other verb stays", answered("monitor"), true],
])("once the card has a download, %s", (_, press, kept) => {
  const state = after(SEARCH_SENT, cardPress(press), landed(SCENE, IMPORT_BLOCKED));
  expect(state.cards.has(SCENE)).toBe(kept);
});

test.each<[string, RunPress, boolean]>([
  ["why no job was started is dropped", { kind: "unanswered", sent: RUN }, false],
  [
    "a job that was started stays",
    { kind: "answered", sent: RUN, answer: { jobId: "job-1", refusal: "none" } },
    true,
  ],
  ["a press on its way stays", { kind: "inFlight", sent: RUN }, true],
])("once a page lands, %s", (_, press, kept) => {
  expect(after({ type: "runPress", press }, landed()).run).toEqual(
    kept ? press : { kind: "atRest" },
  );
});
