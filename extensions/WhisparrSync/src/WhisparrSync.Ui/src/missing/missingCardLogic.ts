/** What one catalogue card draws, derived from the scene the server answered with. */
import {
  ACTION_DID_NOT_REACH_WHISPARR,
  CHOSEN_QUALITY_PROFILE_GONE,
  fillRefusal,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  MISSING_SCENE_IS_EXCLUDED,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_ROOT_FOLDER_FOR_THE_PATH,
  SCENE_SEARCH_IS_WITH_WHISPARR,
  SCENE_SEARCH_NOT_CONFIRMED,
  SEARCH_WITH_NO_ENTRY,
} from "../common/ui/copy";
import type {
  MissingCard,
  MissingPerformerChip,
  MissingSceneState,
  SceneRefusalKind,
} from "../wire";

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

export type CardVerb = "monitor" | "unmonitor" | "search";

/**
 * What one card's action row is doing, and what its last press produced. No answer and a refusal
 * are two fields, because a reader acts differently on the two. Neither carries a word the
 * instance sent back.
 */
export interface CardActionState {
  readonly inFlight: CardVerb | null;
  /**
   * The state the pill draws until the next read lands, or null to draw the read one: either what
   * an unsettled press claims or what the instance answered it.
   */
  readonly optimistic: MissingSceneState | null;
  readonly refusal: SceneRefusalKind | null;
  /** The stored quality profile the refusal names, or null where it names none. */
  readonly goneQualityProfile: string | null;
  /** The library path the refusal names, or null where it names none. */
  readonly libraryPath: string | null;
  /** The last press produced no answer at all. */
  readonly failed: boolean;
  /** What became of the search the last press sent, or null where it sent none. */
  readonly search: "taken" | "notConfirmed" | null;
}

export const CARD_ACTION_AT_REST: CardActionState = {
  inFlight: null,
  optimistic: null,
  refusal: null,
  goneQualityProfile: null,
  libraryPath: null,
  failed: false,
  search: null,
};

export interface CardLine {
  readonly sentence: string;
  /**
   * Success for a search Whisparr took, warning for one Cove could not confirm, muted for another
   * legitimate answer, error otherwise.
   */
  readonly kind: "error" | "warning" | "muted" | "success";
}

// Total by type, so a value added to the wire enum fails the typecheck here rather than falling
// through to no line. Null is a kind that no card's verb is answered with. The muted answer reports
// an absence, not the instance declining.
const LINE_FOR: Record<SceneRefusalKind, CardLine | null> = {
  none: null,
  noInstanceConnected: null,
  callerMayNotReachThisScene: null,
  noIdentityInThisNamespace: null,
  severalIdentitiesInThisNamespace: null,
  didNotReachWhisparr: { sentence: ACTION_DID_NOT_REACH_WHISPARR, kind: "error" },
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

const LINE_FOR_A_SEARCH: Record<"taken" | "notConfirmed", CardLine> = {
  taken: { sentence: SCENE_SEARCH_IS_WITH_WHISPARR, kind: "success" },
  notConfirmed: { sentence: SCENE_SEARCH_NOT_CONFIRMED, kind: "warning" },
};

/**
 * What is stated beneath one card's action row, or null when nothing is. A request that produced
 * no answer reads the same as one the server classified as having reached nothing.
 */
export function cardActionLine(action: CardActionState): CardLine | null {
  if (action.failed) {
    return LINE_FOR.didNotReachWhisparr;
  }
  if (action.refusal !== null) {
    const line = LINE_FOR[action.refusal];
    return line === null ? null : { ...line, sentence: fillRefusal(line.sentence, action) };
  }
  return action.search === null ? null : LINE_FOR_A_SEARCH[action.search];
}

/**
 * Which way the card's monitoring control acts: Unmonitor on a scene Whisparr monitors, Monitor on
 * any other. A press still in the air keeps its own verb, so the control does not flip to the
 * opposite one before Whisparr has answered.
 *
 * @param displayed the state the card's pill draws
 */
export function monitorToggleVerb(
  displayed: MissingSceneState,
  action: CardActionState,
): "monitor" | "unmonitor" {
  if (action.inFlight === "monitor" || action.inFlight === "unmonitor") return action.inFlight;
  return displayed === "monitored" ? "unmonitor" : "monitor";
}

/** The optimistic value while a press is unsettled, and the answered state otherwise. */
export function displayedState(
  answered: MissingSceneState,
  action: CardActionState,
): MissingSceneState {
  return action.optimistic ?? answered;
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
