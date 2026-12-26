/**
 * What this browser's presses on one entity's catalogue are doing. The page itself is a query in
 * `useMissing.ts`; this holds only what no read can answer.
 *
 * Every settle names the entity it was started for, so a press answering after the reader has moved
 * to another entity paints nothing.
 */
import type {
  MissingPageView,
  MissingSceneActionResult,
  MissingSceneState,
  WhisparrEntityKind,
} from "../wire";
import { watchArrival, watchFromAsk, type ArrivalWatch } from "./missingIngestLogic";
import type { MissingRun } from "./missingRunLogic";
import { CARD_ACTION_AT_REST, type CardActionState, type CardVerb } from "./missingCardLogic";
import type { RunReport } from "../common/lib/runReport";
import { SELECTION_AT_REST, type SelectionOutcome } from "./missingSelectionLogic";

export interface MissingEntity {
  readonly kind: WhisparrEntityKind;
  readonly coveId: number;
}

export interface MissingPresses {
  /**
   * Keyed as the provider issued the scene identifier, so two cards mid-flight do not overwrite
   * each other. A scene with no entry here has had no press.
   */
  readonly cardActions: Readonly<Record<string, CardActionState>>;
  /**
   * What the last press of the selection's own verb produced. One value, because there is one
   * selection per page. It names no scene, so nothing here grows with the page.
   */
  readonly bulk: SelectionOutcome;
  /**
   * The run this browser started and is still waiting on, or null where none is.
   *
   * Held apart from `bulk`, which is what the press itself answered: the press settles in
   * milliseconds and the run it enqueued goes on for as long as it takes.
   */
  readonly running: MissingRun | null;
  /**
   * What the last run this browser started says where it left a scene unchanged, searched, or its end
   * is not known, or null where it changed every scene or none has ended. Kept over the reads that
   * land after it, which put `bulk` back at rest.
   */
  readonly runReport: RunReport | null;
  /** How Whisparr's count of the entity's scenes moved over the reads that landed, or null before one. */
  readonly arrival: ArrivalWatch | null;
}

const NO_PRESSES: MissingPresses = {
  cardActions: {},
  bulk: SELECTION_AT_REST,
  running: null,
  runReport: null,
  arrival: null,
};

export interface MissingStore {
  subscribe: (listener: () => void) => () => void;
  getSnapshot: () => MissingPresses;
  /** Declares which entity is on screen. A different one resets the state. */
  mounted: (entity: MissingEntity) => void;
  /**
   * A page read at `readAt` reached the screen. What the presses claimed about the cards gives way
   * to it.
   */
  landed: (entity: MissingEntity, page: MissingPageView, readAt: number) => void;
  /**
   * Whisparr has only now been asked for the entity's scenes, so it is adding them until its count
   * holds again.
   */
  arrivalRestarted: (entity: MissingEntity) => void;
  beginCardAction: (entity: MissingEntity, providerSceneId: string, verb: CardVerb) => void;
  /**
   * The instance answered. A refusal puts the card back as it was before the press, except a search
   * that found no entry, which draws the scene as not added.
   */
  cardActionSettled: (
    entity: MissingEntity,
    providerSceneId: string,
    answer: MissingSceneActionResult,
  ) => void;
  /** The press produced no answer at all, so nothing is claimed about the instance. */
  cardActionFailed: (entity: MissingEntity, providerSceneId: string) => void;
  beginBulk: (entity: MissingEntity, run: MissingRun) => void;
  /**
   * The run `jobId` names is no longer followed, however it ended. A completion
   * naming any other job is ignored: with overlapping presses the first run's end would otherwise
   * clear a second that is still going.
   */
  runEnded: (entity: MissingEntity, jobId: string, report: RunReport | null) => void;
  /** The route answered. A refusal keeps whatever is ticked, so the reader can press again. */
  bulkSettled: (entity: MissingEntity, outcome: SelectionOutcome) => void;
}

const OPTIMISTIC_FOR: Record<CardVerb, MissingSceneState | null> = {
  monitor: "monitored",
  unmonitor: "unmonitored",
  search: null,
};

function sameEntity(a: MissingEntity | null, b: MissingEntity): boolean {
  return a !== null && a.kind === b.kind && a.coveId === b.coveId;
}

export function createMissingStore(): MissingStore {
  let state = NO_PRESSES;
  let onScreen: MissingEntity | null = null;
  let page: MissingPageView | null = null;
  const listeners = new Set<() => void>();

  const emit = (next: MissingPresses) => {
    state = next;
    for (const listener of listeners) listener();
  };

  return {
    subscribe(listener) {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },

    getSnapshot() {
      return state;
    },

    mounted(entity) {
      if (sameEntity(onScreen, entity)) return;
      onScreen = entity;
      page = null;
      emit(NO_PRESSES);
    },

    landed(entity, landedPage, readAt) {
      if (!sameEntity(onScreen, entity)) return;
      page = landedPage;
      emit({
        ...state,
        cardActions: onlyOnScreen(state.cardActions, landedPage),

        // Pruned with the per-scene state: a selection does not survive the page it was made on.
        bulk: SELECTION_AT_REST,
        arrival: watchArrival(state.arrival, landedPage, readAt),
      });
    },

    arrivalRestarted(entity) {
      if (!sameEntity(onScreen, entity)) return;
      emit({ ...state, arrival: watchFromAsk(state.arrival, Date.now()) });
    },

    beginCardAction(entity, providerSceneId, verb) {
      settleCard(entity, providerSceneId, () => ({
        inFlight: verb,

        // The state a monitoring press establishes. A press that does not take clears it.
        optimistic: OPTIMISTIC_FOR[verb],
        refusal: null,
        goneQualityProfile: null,
        libraryPath: null,
        failed: false,
        search: null,
      }));
    },

    cardActionSettled(entity, providerSceneId, answer) {
      settleCard(entity, providerSceneId, (current) => ({
        inFlight: null,

        // No other refusal changes the state the card draws.
        optimistic:
          answer.refusal === "none" || answer.refusal === "whisparrHasNoEntryForScene"
            ? answer.state
            : null,
        refusal: answer.refusal === "none" ? null : answer.refusal,
        goneQualityProfile: answer.goneQualityProfile ?? null,
        libraryPath: answer.libraryPath ?? null,
        failed: false,
        search: searchAnswer(current, answer),
      }));
    },

    cardActionFailed(entity, providerSceneId) {
      settleCard(entity, providerSceneId, () => ({
        inFlight: null,
        optimistic: null,
        refusal: null,
        goneQualityProfile: null,
        libraryPath: null,
        failed: true,
        search: null,
      }));
    },

    beginBulk(entity, run) {
      if (!sameEntity(onScreen, entity)) return;
      emit({ ...state, bulk: { kind: "inFlight" }, running: run, runReport: null });
    },

    // A press that started nothing leaves no run to wait on, so the cards stop saying they are
    // being worked through and the reason takes their place.
    bulkSettled(entity, outcome) {
      if (!sameEntity(onScreen, entity)) return;
      emit({
        ...state,
        bulk: outcome,
        running:
          outcome.kind === "started" && state.running !== null
            ? { ...state.running, jobId: outcome.jobId }
            : null,
      });
    },

    runEnded(entity, jobId, report) {
      if (!sameEntity(onScreen, entity)) return;
      if (state.running?.jobId !== jobId) return;
      emit({ ...state, bulk: SELECTION_AT_REST, running: null, runReport: report });
    },
  };

  // Applies `next` to one card, and only while that card is still on screen.
  function settleCard(
    entity: MissingEntity,
    providerSceneId: string,
    next: (current: CardActionState) => CardActionState,
  ) {
    if (!sameEntity(onScreen, entity) || !carries(page, providerSceneId)) return;
    emit({
      ...state,
      cardActions: {
        ...state.cardActions,
        [providerSceneId]: next(state.cardActions[providerSceneId] ?? CARD_ACTION_AT_REST),
      },
    });
  }
}

function searchAnswer(
  pressed: CardActionState,
  answer: MissingSceneActionResult,
): CardActionState["search"] {
  if (answer.refusal !== "none" || pressed.inFlight !== "search") return null;
  return answer.searchIsWithWhisparr ? "taken" : "notConfirmed";
}

function carries(page: MissingPageView | null, providerSceneId: string): boolean {
  return page?.cards.some((card) => card.providerSceneId === providerSceneId) ?? false;
}

// Drops every entry for a scene the page no longer carries.
// The press's own reporting is kept and its state is not: a reader who pressed and was refused
// still needs the reason, while the state a page carries was read from the instance and outranks
// the one the press's own answer claimed. A search that led to a download is told by the download.
function onlyOnScreen(
  actions: Readonly<Record<string, CardActionState>>,
  page: MissingPageView,
): Readonly<Record<string, CardActionState>> {
  const kept: Record<string, CardActionState> = {};
  for (const card of page.cards) {
    if (Object.hasOwn(actions, card.providerSceneId)) {
      const held = actions[card.providerSceneId];
      kept[card.providerSceneId] =
        held.inFlight === null
          ? { ...held, optimistic: null, search: card.download == null ? held.search : null }
          : held;
    }
  }
  return kept;
}
