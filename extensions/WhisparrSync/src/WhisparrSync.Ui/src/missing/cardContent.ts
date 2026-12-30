import {
  CHANGE_DID_NOT_FINISH,
  PRESS_WAS_REFUSED,
  SCENE_SEARCH_IS_WITH_WHISPARR,
  SCENE_SEARCH_NOT_CONFIRMED,
  searchWhilePaused,
  WHISPARR_REFUSED_THE_READ,
} from "../common/ui/copy";
import type { Press } from "../common/lib/press";
import { describeRefusal } from "../common/lib/refusal";
import { removalLine, type RemovalPress } from "../common/lib/removalLine";
import type { Outcome } from "../common/ui/OutcomeLine";
import type {
  MissingBulkVerb,
  MissingCard,
  MissingOwnedCopy,
  MissingPerformerChip,
  MissingSceneActionResult,
  Refusal,
  SceneDownload,
  SceneDownloadStage,
  WhisparrEntityState,
} from "../wire";
import { mayHaveScene, MISSING_SCENE_IS_EXCLUDED, SEARCH_WITH_NO_ENTRY } from "./missingCopy";

const PERFORMER_CHIP_LIMIT = 4;

/** The accent is a download with no problem. The other two wait for the user. */
export const DOWNLOAD_VARIANT = {
  queued: "accent",
  downloading: "accent",
  paused: "accent",
  pending: "accent",
  waitingToImport: "accent",
  importing: "accent",
  downloaded: "accent",
  importBlocked: "amber",
  warning: "amber",
  downloadFailed: "red",
  importFailed: "red",
} as const satisfies Record<SceneDownloadStage, string>;

/** A paused one waits for the user, and a pending one for a delay that can take days. */
const MOVING_STAGES: ReadonlySet<SceneDownloadStage> = new Set([
  "queued",
  "downloading",
  "waitingToImport",
  "importing",
  "downloaded",
]);

export function aDownloadIsMoving(downloads: readonly SceneDownload[]): boolean {
  return downloads.some(({ stage }) => MOVING_STAGES.has(stage));
}

export interface CardMetaRow {
  readonly releaseDate: string | null;
  readonly notReleasedYet: boolean;
  readonly studioName: string | null;
}

/** Null for a row the scene carries no value for. */
export interface CardRows {
  readonly meta: CardMetaRow | null;
  readonly performers: readonly MissingPerformerChip[] | null;
  readonly description: string | null;
}

export interface CardPress {
  readonly press: Press<MissingBulkVerb, MissingSceneActionResult> | RemovalPress<"removeDownload">;
  /** The card then draws the state of that read. */
  readonly readSince: boolean;
}

/** Each one can download the scene, so Cove stops it where the library may already have the file. */
export type StoppableVerb = Extract<MissingBulkVerb, "monitor" | "search">;

/** A press that Cove stopped. The user can go on with it. */
export interface StoppedPress {
  readonly verb: StoppableVerb;
  /** Null where the caller may not see the video. */
  readonly video: MissingOwnedCopy | null;
}

// A search leaves the state as it was. Only the answer says what a scene is once its exclusion is
// removed.
const ASKED_FOR: Record<MissingBulkVerb, WhisparrEntityState | null> = {
  monitor: "monitored",
  unmonitor: "unmonitored",
  search: null,
  exclude: "excluded",
  removeExclusion: null,
};

const problem = (sentence: string): Outcome => ({ sentence, mark: "problem" });

// A card names its scene by the source's own ID, so a refusal over the IDs of a video in the
// library does not apply here.
function refusedLine(verb: MissingBulkVerb, refusal: Refusal): Outcome | null {
  // Exclude can unmonitor the scene before Whisparr refuses to exclude it, so its refusal does not
  // say that nothing was changed.
  if (verb === "exclude" && refusal.kind === "instanceRefused") {
    return problem(WHISPARR_REFUSED_THE_READ);
  }
  switch (refusal.kind) {
    // An absence, not Whisparr declining.
    case "whisparrHasNoEntryForScene":
      return { sentence: SEARCH_WITH_NO_ENTRY, mark: "info" };
    case "sceneIsExcluded":
      return problem(MISSING_SCENE_IS_EXCLUDED);
    case "noIdentityInThisNamespace":
    case "severalIdentitiesInThisNamespace":
      return problem(CHANGE_DID_NOT_FINISH);
    default: {
      const sentence = describeRefusal(refusal, { kind: "scene", source: null }, "action");
      return sentence === null ? null : problem(sentence);
    }
  }
}

/** Null where no press was stopped, and once the page shows what the press asked for. */
export function stoppedPress(
  card: CardPress | undefined,
  onPage: WhisparrEntityState,
): StoppedPress | null {
  if (card?.press.kind !== "answered" || card.press.sent === "removeDownload") return null;
  const { sent, answer } = card.press;
  if (answer.refusal.kind !== "libraryMayHaveScene" || ASKED_FOR[sent] === onPage) return null;
  return sent === "monitor" || sent === "search" ? { verb: sent, video: answer.ownedCopy } : null;
}

/**
 * @param onPage the scene as the page names it. A press whose answer was lost and that its state
 * shows as made has nothing to say
 */
export function cardPressLine(
  card: CardPress | undefined,
  onPage: Pick<MissingCard, "state" | "downloads">,
  provider: string,
  canResume: boolean,
): Outcome | null {
  const stopped = stoppedPress(card, onPage.state);
  if (stopped !== null) return problem(mayHaveScene(stopped.video?.title ?? null, provider));
  if (card === undefined || card.press.kind === "atRest") return null;
  if (card.press.sent === "removeDownload") {
    return removalLine(card.press, card.readSince ? onPage : null);
  }
  switch (card.press.kind) {
    case "inFlight":
      return null;
    case "unanswered":
      return ASKED_FOR[card.press.sent] === onPage.state ? null : problem(CHANGE_DID_NOT_FINISH);
    case "refused":
      return problem(PRESS_WAS_REFUSED[card.press.by]);
    case "answered":
      if (card.press.answer.refusal.kind === "downloadsPaused") {
        return problem(searchWhilePaused(canResume));
      }
      return answeredLine(card.press.sent, card.press.answer, onPage.state);
  }
}

function answeredLine(
  verb: MissingBulkVerb,
  answer: MissingSceneActionResult,
  onPage: WhisparrEntityState,
): Outcome | null {
  if (answer.refusal.kind === "didNotReachWhisparr" && ASKED_FOR[verb] === onPage) return null;
  if (answer.refusal.kind !== "none") return refusedLine(verb, answer.refusal);
  if (verb !== "search") return null;
  return answer.searchIsWithWhisparr
    ? { sentence: SCENE_SEARCH_IS_WITH_WHISPARR, mark: "done" }
    : { sentence: SCENE_SEARCH_NOT_CONFIRMED, mark: "problem" };
}

/**
 * A press in flight keeps its own verb, so the control does not flip to the opposite one before
 * Whisparr has answered.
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

/** What an answer names until the page is read again, and what the page names otherwise. */
export function displayedState(
  onPage: WhisparrEntityState,
  card: CardPress | undefined,
): WhisparrEntityState {
  if (card?.press.kind !== "answered" || card.readSince) return onPage;
  if (card.press.sent === "removeDownload") {
    return card.press.answer.outcome === "nothingChanged" || onPage === "excluded"
      ? onPage
      : "unmonitored";
  }
  const { refusal, state } = card.press.answer;
  return refusal.kind === "none" || refusal.kind === "whisparrHasNoEntryForScene" ? state : onPage;
}

/** Without the ones that a removal took away, until the page is read again. */
export function displayedDownloads(
  onPage: readonly SceneDownload[],
  card: CardPress | undefined,
): readonly SceneDownload[] {
  if (card?.press.kind !== "answered" || card.press.sent !== "removeDownload" || card.readSince) {
    return onPage;
  }
  const { outcome } = card.press.answer;
  return outcome === "removed" || outcome === "noDownloadFound"
    ? onPage.filter(({ canBeRemoved }) => !canBeRemoved)
    : onPage;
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
    meta:
      releaseDate === null && studioName === null
        ? null
        : { releaseDate, notReleasedYet: card.notReleasedYet, studioName },
    performers: card.performers.length === 0 ? null : card.performers,
    description: present(card.description),
  };
}

function present(value: string | null | undefined): string | null {
  return value === null || value === undefined || value.trim() === "" ? null : value;
}
