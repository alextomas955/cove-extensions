/**
 * What this browser's presses on the tab came to, and how Whisparr's count of the scenes moved while
 * the tab was open. No read of the page answers either.
 */
import type { MissingPageView } from "../wire";
import { watchArrival, watchFromAsk, type ArrivalWatch } from "./catalogueGapLogic";
import type { CardPress } from "./missingCardLogic";
import { startedNothing, type RunPress } from "./missingRunLogic";

export interface MissingPresses {
  /** The last press on each card of the page, by the scene's identifier at the provider. */
  readonly cards: ReadonlyMap<string, CardPress>;
  /** The last press over the ticked scenes or over the whole list. */
  readonly run: RunPress;
  /** How Whisparr's count moved over the reads that landed, or null before one. */
  readonly arrival: ArrivalWatch | null;
}

export const NO_PRESSES: MissingPresses = {
  cards: new Map(),
  run: { kind: "atRest" },
  arrival: null,
};

export type MissingEvent =
  | {
      readonly type: "cardPress";
      readonly providerSceneId: string;
      readonly press: CardPress["press"];
    }
  | { readonly type: "runPress"; readonly press: RunPress }
  /** A page read at `readAt` reached the screen. */
  | { readonly type: "landed"; readonly page: MissingPageView; readonly readAt: number }
  /** Whisparr has only now been asked for the entity's scenes, so it adds them from here on. */
  | { readonly type: "scenesAsked"; readonly at: number };

export function afterEvent(state: MissingPresses, event: MissingEvent): MissingPresses {
  switch (event.type) {
    case "cardPress": {
      const { providerSceneId, press } = event;
      // The card left the page before its press was answered.
      if (press.kind !== "inFlight" && !state.cards.has(providerSceneId)) return state;
      return {
        ...state,
        cards: new Map(state.cards).set(providerSceneId, { press, readSince: false }),
      };
    }
    case "runPress":
      return { ...state, run: event.press };
    case "landed":
      return {
        cards: stillToTell(state.cards, event.page),
        // What a run reported outlasts the read that its end sets off. A press that started none
        // was over the page this one replaces.
        run: startedNothing(state.run) ? NO_PRESSES.run : state.run,
        arrival: watchArrival(state.arrival, event.page, event.readAt),
      };
    case "scenesAsked":
      return { ...state, arrival: watchFromAsk(state.arrival, event.at) };
  }
}

// The presses on the cards that `page` carries. What a press answered stays, because the read does
// not say it, except for a search that led to a download, which the card shows.
function stillToTell(
  cards: MissingPresses["cards"],
  page: MissingPageView,
): MissingPresses["cards"] {
  const kept = new Map<string, CardPress>();
  for (const { providerSceneId, download } of page.cards) {
    const held = cards.get(providerSceneId);
    if (held === undefined) continue;
    const { press } = held;
    const foundOne =
      download != null &&
      press.kind === "answered" &&
      press.sent === "search" &&
      press.answer.refusal === "none";
    if (!foundOne) {
      kept.set(providerSceneId, press.kind === "inFlight" ? held : { press, readSince: true });
    }
  }
  return kept;
}
