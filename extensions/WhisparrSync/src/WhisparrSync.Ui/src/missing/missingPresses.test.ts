import { expect, test } from "vitest";

import {
  missingActionResult,
  missingCard,
  missingPage,
  refusal,
  sceneDownload,
} from "../common/lib/testAnswers";
import type { MissingBulkVerb, MissingSceneActionResult, SceneDownload } from "../wire";
import type { CardPress } from "./cardContent";
import {
  afterEvent,
  followsDownloads,
  NO_PRESSES,
  pageWithout,
  sceneToReport,
  type MissingEvent,
} from "./missingPresses";
import type { MissingRun, RunPress } from "./missingRun";

const SCENE = "scene-a";

const PRESSED = { providerSceneId: SCENE, title: "Two Tents by a Road", sceneUrl: null };

const RUN: MissingRun = { kind: "scenes", verb: "monitor", providerSceneIds: [SCENE] };

function landed(providerSceneId = SCENE, download: SceneDownload | null = null): MissingEvent {
  const page = missingPage({
    cards: [missingCard({ providerSceneId, downloads: download === null ? [] : [download] })],
  });
  return { type: "landed", page, readAt: 0 };
}

function cardPress(press: CardPress["press"]): MissingEvent {
  return { type: "cardPress", scene: PRESSED, press };
}

function answered(
  sent: MissingBulkVerb,
  over: Partial<MissingSceneActionResult> = {},
): CardPress["press"] {
  return {
    kind: "answered",
    sent,
    answer: missingActionResult(over),
  };
}

const after = (...events: MissingEvent[]) => events.reduce(afterEvent, NO_PRESSES);

const MONITOR_SENT = cardPress({ kind: "inFlight", sent: "monitor" });
const SEARCH_SENT = cardPress({ kind: "inFlight", sent: "search" });

test("a card's press that waits is as it was after a page lands", () =>
  expect(after(MONITOR_SENT, landed()).cards.get(SCENE)).toEqual({
    press: { kind: "inFlight", sent: "monitor" },
    readSince: false,
  }));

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

const REFUSED = cardPress(answered("monitor", { refusal: refusal("instanceRefused") }));

test.each<[string, MissingEvent[]]>([
  ["the reader is back on its page", [landed("scene-b"), landed(), REFUSED]],
  ["the reader is on another page", [landed("scene-b"), REFUSED, landed()]],
])("a press answered while %s is still told on its card", (_, events) =>
  expect(after(MONITOR_SENT, ...events).cards.get(SCENE)?.press).toEqual(
    answered("monitor", { refusal: refusal("instanceRefused") }),
  ),
);

test("an answered press is forgotten once its card leaves the page", () =>
  expect(after(MONITOR_SENT, REFUSED, landed("scene-b")).cards.size).toBe(0));

const IMPORT_BLOCKED: SceneDownload = {
  stage: "importBlocked",
  percent: null,
  reason: null,
  canBeRemoved: false,
  needsADecision: true,
};

test.each<[string, CardPress["press"], boolean]>([
  ["a search Whisparr took is dropped", answered("search"), false],
  [
    "a refused search stays",
    answered("search", { refusal: refusal("whisparrHasNoEntryForScene") }),
    true,
  ],
  ["any other verb stays", answered("monitor"), true],
])("once the card has a download, %s", (_, press, kept) => {
  const state = after(SEARCH_SENT, cardPress(press), landed(SCENE, IMPORT_BLOCKED));
  expect(state.cards.has(SCENE)).toBe(kept);
});

const queued = (stage: SceneDownload["stage"]) =>
  landed(SCENE, { stage, percent: null, reason: null, canBeRemoved: false, needsADecision: false });

test.each<[string, MissingEvent[], boolean]>([
  ["nothing was searched for or downloaded", [landed()], false],
  ["a search was sent", [{ type: "searchSent", at: 0 }], true],
  ["a card downloads", [queued("downloading")], true],
  ["a file left the queue and is still to be imported", [queued("importing"), landed()], true],
  ["a download waits for the user", [queued("importBlocked")], false],
  ["a download is paused", [queued("paused")], false],
  ["a download waits out a delay", [queued("pending")], false],
  ["a download waits its turn", [queued("queued")], true],
  [
    "the second download of a scene goes on",
    [
      {
        type: "landed",
        readAt: 0,
        page: missingPage({
          cards: [
            missingCard({
              downloads: [sceneDownload({ stage: "importBlocked" }), sceneDownload()],
            }),
          ],
        }),
      },
    ],
    true,
  ],
])("whether the list is read by itself after %s", (_, events, follows) => {
  const state = after(...events);
  expect(followsDownloads(state, 119_999)).toBe(follows);
  expect(followsDownloads(state, 120_000)).toBe(false);
});

test("a card that leaves the list takes itself out of the page's counts", () => {
  const monitored = missingCard({ providerSceneId: SCENE, state: "monitored" });
  const other = missingCard({ providerSceneId: "scene-b" });
  const page = missingPage({
    cards: [monitored, other],
    catalogueSize: 12,
    monitoredCount: 4,
    excludedCount: 2,
  });

  const excluded = { ...PRESSED, by: "exclude", state: "excluded" } as const;
  const back = { ...PRESSED, by: "removeExclusion", state: "unmonitored" } as const;
  expect(pageWithout(page, excluded)).toEqual({
    ...page,
    cards: [other],
    catalogueSize: 11,
    monitoredCount: 3,
    excludedCount: 3,
  });
  expect(pageWithout(page, back).excludedCount).toBe(1);
  const without = missingPage({ cards: [other], catalogueSize: 12 });
  expect(pageWithout(without, excluded)).toBe(without);
});

test("the last scene that left is reported on the list it left, until a run is started", () => {
  const excluded = after(cardPress(answered("exclude", { state: "excluded" }))).left;
  const page = missingPage();
  expect(sceneToReport(excluded, page, false)).toEqual({
    ...PRESSED,
    by: "exclude",
    state: "excluded",
  });
  expect(sceneToReport(excluded, page, true)).toBeNull();

  const back = after(cardPress(answered("removeExclusion", { state: "monitored" }))).left;
  expect(sceneToReport(back, page, true)).toEqual({
    ...PRESSED,
    by: "removeExclusion",
    state: "monitored",
  });
  expect(sceneToReport(back, page, false)).toBeNull();

  const again = missingPage({ cards: [missingCard({ providerSceneId: SCENE })] });
  expect(sceneToReport(excluded, again, false)).toBeNull();

  const run: MissingEvent = { type: "runPress", press: { kind: "inFlight", sent: RUN } };
  expect(after(cardPress(answered("exclude")), MONITOR_SENT).left).not.toBeNull();
  expect(after(cardPress(answered("exclude")), run).left).toBeNull();
});

test.each([
  ["a refused Exclude", answered("exclude", { refusal: refusal("instanceRefused") })],
  ["Monitor", answered("monitor")],
])("%s reports no scene as gone", (_, press) => expect(after(cardPress(press)).left).toBeNull());

test.each<[string, RunPress, boolean]>([
  ["why no job was started is dropped", { kind: "unanswered", sent: RUN, notTaken: false }, false],
  [
    "a job that was started stays",
    { kind: "answered", sent: RUN, answer: { jobId: "job-1" } },
    true,
  ],
  ["a press on its way stays", { kind: "inFlight", sent: RUN }, true],
])("once a page lands, %s", (_, press, kept) =>
  expect(after({ type: "runPress", press }, landed()).run).toEqual(
    kept ? press : { kind: "atRest" },
  ),
);
