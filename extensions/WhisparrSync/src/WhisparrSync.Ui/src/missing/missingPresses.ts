import type { MissingBulkVerb, MissingCard, MissingPageView, WhisparrEntityState } from "../wire";
import { watchArrival, watchFromAsk, type ArrivalWatch } from "./catalogueGap";
import { aDownloadIsMoving, type CardPress } from "./cardContent";
import { startedNothing, type RunPress } from "./missingRun";

/** The scene of a card. */
export type PressedScene = Pick<MissingCard, "providerSceneId" | "title" | "sceneUrl">;

/** Each one takes the card off the list it is on. */
type ExclusionVerb = Extract<MissingBulkVerb, "exclude" | "removeExclusion">;

export interface SceneThatLeft extends PressedScene {
  readonly by: ExclusionVerb;
  /** What the press answered. A scene can still be monitored once its exclusion is removed. */
  readonly state: WhisparrEntityState;
}

export interface MissingPresses {
  /**
   * By the scene's identifier at the source. Holds each press that still waits on another page too.
   */
  readonly cards: ReadonlyMap<string, CardPress>;
  readonly run: RunPress;
  /** Whether the last press on the selection was a search that a pause of the downloads held back. */
  readonly searchHeldBack: boolean;
  /** The last scene that a card's own press took off the list. */
  readonly left: SceneThatLeft | null;
  /**
   * When a search was last sent, a download last seen to move, or a release last seen to stop
   * waiting, in epoch milliseconds. Null before any of them.
   */
  readonly downloadsAsOf: number | null;
  /** The scenes on the last page whose release waits out a delay, by their identifier at the source. */
  readonly delayed: readonly string[];
  /** Null before a read landed. */
  readonly arrival: ArrivalWatch | null;
}

export const NO_PRESSES: MissingPresses = {
  cards: new Map(),
  run: { kind: "atRest" },
  searchHeldBack: false,
  left: null,
  downloadsAsOf: null,
  delayed: [],
  arrival: null,
};

export type MissingEvent =
  | {
      readonly type: "cardPress";
      readonly scene: PressedScene;
      readonly press: CardPress["press"];
    }
  | { readonly type: "runPress"; readonly press: RunPress }
  /** The user pressed Search on the selection, which asks its question unless it is held back. */
  | { readonly type: "searchPressed"; readonly heldBack: boolean }
  | { readonly type: "landed"; readonly page: MissingPageView; readonly readAt: number }
  /** Whisparr searches from here on, and what it finds shows on the cards later. */
  | { readonly type: "searchSent"; readonly at: number }
  /** Whisparr has only now been asked for the entity's scenes, so it adds them from here on. */
  | { readonly type: "scenesAsked"; readonly at: number };

export function afterEvent(state: MissingPresses, event: MissingEvent): MissingPresses {
  switch (event.type) {
    case "cardPress": {
      const { scene, press } = event;
      return {
        ...state,
        cards: new Map(state.cards).set(scene.providerSceneId, { press, readSince: false }),
        // Kept through the next press, so the cards do not move under the pointer.
        left: sceneThatLeft(scene, press) ?? state.left,
      };
    }
    case "runPress":
      return { ...state, run: event.press, searchHeldBack: false, left: null };
    case "searchPressed":
      return {
        ...state,
        searchHeldBack: event.heldBack,
        left: event.heldBack ? null : state.left,
      };
    case "landed": {
      const delayed = delayedOn(event.page);
      return {
        ...state,
        cards: stillToTell(state.cards, event.page),
        // What a run reported outlasts the read that its end sets off. A press that started none
        // was about the page this one replaces.
        run: startedNothing(state.run) ? NO_PRESSES.run : state.run,
        // Whisparr takes a release off its waiting list before the download is in its queue, so a
        // read in between shows neither.
        downloadsAsOf:
          event.page.cards.some(({ downloads }) => aDownloadIsMoving(downloads)) ||
          state.delayed.some((waited) => !delayed.includes(waited))
            ? event.readAt
            : state.downloadsAsOf,
        delayed,
        arrival: watchArrival(state.arrival, event.page, event.readAt),
      };
    }
    case "searchSent":
      return { ...state, downloadsAsOf: event.at };
    case "scenesAsked":
      return { ...state, arrival: watchFromAsk(state.arrival, event.at) };
  }
}

function delayedOn(page: MissingPageView): readonly string[] {
  return page.cards
    .filter(({ downloads }) => downloads.some(({ stage }) => stage === "pending"))
    .map(({ providerSceneId }) => providerSceneId);
}

/** Null for a press that left the scene on its list. */
export function sceneThatLeft(
  scene: PressedScene,
  press: CardPress["press"],
): SceneThatLeft | null {
  if (press.kind !== "answered" || press.sent === "removeDownload") return null;
  if (press.answer.refusal.kind !== "none") return null;
  return press.sent === "exclude" || press.sent === "removeExclusion"
    ? { ...scene, by: press.sent, state: press.answer.state }
    : null;
}

/** A held page as the next read answers it once the scene left the list. */
export function pageWithout(
  page: MissingPageView,
  { providerSceneId, by }: SceneThatLeft,
): MissingPageView {
  const card = page.cards.find((one) => one.providerSceneId === providerSceneId);
  if (card === undefined) return page;
  return {
    ...page,
    cards: page.cards.filter((one) => one !== card),
    catalogueSize: page.catalogueSize - 1,
    monitoredCount: page.monitoredCount - (card.state === "monitored" ? 1 : 0),
    excludedCount: page.excludedCount + (by === "exclude" ? 1 : -1),
  };
}

/**
 * Null where the list on screen is not the one the scene left, or shows the scene again.
 *
 * @param showsExcluded whether the list on screen is the one of the excluded scenes
 */
export function sceneToReport(
  left: SceneThatLeft | null,
  page: MissingPageView | null,
  showsExcluded: boolean,
): SceneThatLeft | null {
  if (left === null || showsExcluded !== (left.by === "removeExclusion")) return null;
  return page?.cards.some((card) => card.providerSceneId === left.providerSceneId) ? null : left;
}

/**
 * Long enough for a search to end and for Cove to import a file that left Whisparr's queue. After it
 * the cards change only when the user acts, so a search that found nothing does not keep the tab
 * reading.
 */
const FOLLOW_DOWNLOADS_MS = 120_000;

export function followsDownloads({ downloadsAsOf }: MissingPresses, now: number): boolean {
  return downloadsAsOf !== null && now - downloadsAsOf < FOLLOW_DOWNLOADS_MS;
}

// A press that waits stays, also while its card is on another page. An answered one stays while
// `page` carries its card, except for a search that led to a download, which the card shows.
function stillToTell(
  cards: MissingPresses["cards"],
  page: MissingPageView,
): MissingPresses["cards"] {
  const kept = new Map<string, CardPress>();
  for (const [providerSceneId, held] of cards) {
    const { press } = held;
    if (press.kind === "inFlight") {
      kept.set(providerSceneId, held);
      continue;
    }
    const card = page.cards.find((one) => one.providerSceneId === providerSceneId);
    const foundOne =
      card !== undefined &&
      card.downloads.length > 0 &&
      press.kind === "answered" &&
      press.sent === "search" &&
      press.answer.refusal.kind === "none";
    if (card !== undefined && !foundOne) kept.set(providerSceneId, { press, readSince: true });
  }
  return kept;
}
