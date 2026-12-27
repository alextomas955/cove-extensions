/** What one catalogue card draws, derived from the scene the server answered with. */
import {
  callerMayNotReach,
  CHANGE_DID_NOT_FINISH,
  CHOSEN_QUALITY_PROFILE_GONE,
  fillRefusal,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_INSTANCE_CONNECTED,
  NO_ROOT_FOLDER_FOR_THE_PATH,
  PRESS_WAS_REFUSED,
  SCENE_SEARCH_IS_WITH_WHISPARR,
  SCENE_SEARCH_NOT_CONFIRMED,
} from "../common/ui/copy";
import type { Press } from "../common/lib/pressLogic";
import type { StatusOutcome } from "../common/ui/OutcomeLine";
import type {
  MissingBulkVerb,
  MissingCard,
  MissingPerformerChip,
  MissingSceneActionResult,
  SceneRefusalKind,
  WhisparrEntityState,
} from "../wire";
import { MISSING_SCENE_IS_EXCLUDED, SEARCH_WITH_NO_ENTRY } from "./missingCopy";

/** Performers beyond this become a count. */
const PERFORMER_CHIP_LIMIT = 4;

export interface CardMetaRow {
  readonly releaseDate: string | null;
  readonly studioName: string | null;
}

/**
 * The rows one card draws. A row the scene carries no value for is null, and the view omits it
 * rather than drawing an empty strip that would read as a value the card failed to render.
 */
export interface CardRows {
  readonly meta: CardMetaRow | null;
  readonly performers: readonly MissingPerformerChip[] | null;
  readonly description: string | null;
}

/** The last press on one card's verbs. */
export interface CardPress {
  readonly press: Press<MissingBulkVerb, MissingSceneActionResult>;
  /** The page was read after the press was answered, so the card draws the state of that read. */
  readonly readSince: boolean;
}

// The state that shows a verb took effect. A search leaves the state as it was.
const ASKED_FOR: Record<MissingBulkVerb, WhisparrEntityState | null> = {
  monitor: "monitored",
  unmonitor: "unmonitored",
  search: null,
};

// Total by type, so a value added to the wire enum fails the typecheck here rather than falling
// through to no line. Null is a kind that no card's verb is answered with, or one whose state the
// card already shows. The muted answer reports an absence, not the instance declining.
const LINE_FOR: Record<SceneRefusalKind, StatusOutcome | null> = {
  none: null,
  noInstanceConnected: { sentence: NO_INSTANCE_CONNECTED, kind: "error" },
  callerMayNotReachThisScene: { sentence: callerMayNotReach("scene"), kind: "error" },
  noIdentityInThisNamespace: { sentence: CHANGE_DID_NOT_FINISH, kind: "error" },
  severalIdentitiesInThisNamespace: { sentence: CHANGE_DID_NOT_FINISH, kind: "error" },
  didNotReachWhisparr: { sentence: CHANGE_DID_NOT_FINISH, kind: "error" },
  instanceRefused: { sentence: INSTANCE_REFUSED, kind: "error" },
  answerTooLargeToRead: { sentence: INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ, kind: "error" },
  instanceOffersNoQualityProfile: {
    sentence: INSTANCE_OFFERS_NO_QUALITY_PROFILE,
    kind: "error",
  },
  instanceOffersNoRootFolder: { sentence: INSTANCE_OFFERS_NO_ROOT_FOLDER, kind: "error" },
  noAgreedRootForThisEntity: { sentence: NO_AGREED_ROOT_FOR_THIS_ENTITY, kind: "error" },
  noRootFolderInThisLibraryPath: { sentence: NO_ROOT_FOLDER_FOR_THE_PATH, kind: "error" },
  chosenQualityProfileGone: { sentence: CHOSEN_QUALITY_PROFILE_GONE, kind: "error" },
  whisparrHasNoEntryForScene: { sentence: SEARCH_WITH_NO_ENTRY, kind: "muted" },
  whisparrAlreadyHoldsThisScene: null,
  whisparrIsNotMonitoringThisScene: null,
  sceneIsExcluded: { sentence: MISSING_SCENE_IS_EXCLUDED, kind: "error" },
  sceneIsNotExcluded: null,
  sceneIsAlreadyExcluded: null,
  sceneIsAlreadyInThatState: null,
};

/**
 * What is stated beneath one card's action row, or null when nothing is.
 *
 * @param onPage the state the page names. A press whose answer was lost and that this state shows as
 *   made has nothing to say
 */
export function cardPressLine(
  card: CardPress | undefined,
  onPage: WhisparrEntityState,
): StatusOutcome | null {
  switch (card?.press.kind) {
    case undefined:
    case "atRest":
    case "inFlight":
      return null;
    case "unanswered":
      return ASKED_FOR[card.press.sent] === onPage ? null : LINE_FOR.didNotReachWhisparr;
    case "refused":
      return { sentence: PRESS_WAS_REFUSED[card.press.by], kind: "error" };
    case "answered":
      return answeredLine(card.press.sent, card.press.answer, onPage);
  }
}

function answeredLine(
  verb: MissingBulkVerb,
  answer: MissingSceneActionResult,
  onPage: WhisparrEntityState,
): StatusOutcome | null {
  if (answer.refusal === "didNotReachWhisparr" && ASKED_FOR[verb] === onPage) return null;
  if (answer.refusal !== "none") {
    const line = LINE_FOR[answer.refusal];
    return line === null ? null : { ...line, sentence: fillRefusal(line.sentence, answer) };
  }
  if (verb !== "search") return null;
  return answer.searchIsWithWhisparr
    ? { sentence: SCENE_SEARCH_IS_WITH_WHISPARR, kind: "success" }
    : { sentence: SCENE_SEARCH_NOT_CONFIRMED, kind: "warning" };
}

/**
 * Which way the card's monitoring control acts: Unmonitor on a scene Whisparr monitors, Monitor on
 * any other. A press still in the air keeps its own verb, so the control does not flip to the
 * opposite one before Whisparr has answered.
 *
 * @param displayed the state the card's pill draws
 */
export function monitorToggleVerb(
  displayed: WhisparrEntityState,
  card: CardPress | undefined,
): "monitor" | "unmonitor" {
  const sent = card?.press.kind === "inFlight" ? card.press.sent : null;
  if (sent === "monitor" || sent === "unmonitor") return sent;
  return displayed === "monitored" ? "unmonitor" : "monitor";
}

/**
 * The state the card draws: what its press asks for until the answer, then what the answer names
 * until the page is read again, and what the page names otherwise.
 *
 * A search that found no entry draws the scene as not added. No other refusal changes the state.
 */
export function displayedState(
  onPage: WhisparrEntityState,
  card: CardPress | undefined,
): WhisparrEntityState {
  if (card?.press.kind === "inFlight") return ASKED_FOR[card.press.sent] ?? onPage;
  if (card?.press.kind !== "answered" || card.readSince) return onPage;
  const { refusal, state } = card.press.answer;
  return refusal === "none" || refusal === "whisparrHasNoEntryForScene" ? state : onPage;
}

export function visiblePerformerChips(
  performers: readonly MissingPerformerChip[],
): readonly MissingPerformerChip[] {
  return performers.slice(0, PERFORMER_CHIP_LIMIT);
}

export function overflowChipCount(performers: readonly MissingPerformerChip[]): number {
  return Math.max(0, performers.length - PERFORMER_CHIP_LIMIT);
}

export function deriveCardRows(card: MissingCard): CardRows {
  const releaseDate = present(card.releaseDate);
  const studioName = present(card.studioName);

  return {
    meta: releaseDate === null && studioName === null ? null : { releaseDate, studioName },
    performers: card.performers.length === 0 ? null : card.performers,
    description: present(card.description),
  };
}

// Null where the value is absent or blank.
function present(value: string | null | undefined): string | null {
  return value === null || value === undefined || value.trim() === "" ? null : value;
}
