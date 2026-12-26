/** The background run this tab started: which cards it covers, and what the tab says of it. */
import type { MissingBulkEnqueued, MissingBulkVerb } from "../wire";
import type { Press } from "../common/lib/pressLogic";
import { problemIn, unshownResult, type Run } from "../common/lib/run";
import { RUN_WAS_NOT_STARTED, SETUP_INCOMPLETE_REFUSED } from "../common/ui/copy";
import type { StatusOutcome } from "../common/ui/OutcomeLine";
import type { ListNames } from "./missingCopy";
import { reasonSentence } from "./missingStatesLogic";
import type { MissingView } from "./missingUrlLogic";

/** The part of a view that decides which scenes are in the list. */
export type RunNarrowing = Pick<MissingView, "q" | "filters">;

/** The verbs over a whole list. Neither downloads by itself. */
export type MarkAllVerb = Exclude<MissingBulkVerb, "search">;

/** One run's verb, with the scenes it covers or the narrowing whose every scene it covers. */
export type MissingRun =
  | {
      readonly kind: "scenes";
      readonly verb: MissingBulkVerb;
      readonly providerSceneIds: readonly string[];
    }
  | { readonly kind: "everything"; readonly verb: MarkAllVerb; readonly narrowing: RunNarrowing };

/** The press that starts a run, from the request to the answer that names the job. */
export type RunPress = Press<MissingRun, MissingBulkEnqueued>;

/** Whether the press is over and no job came of it. */
export function startedNothing(press: RunPress): boolean {
  switch (press.kind) {
    case "atRest":
    case "inFlight":
      return false;
    case "refused":
    case "unanswered":
      return true;
    case "answered":
      return press.answer.jobId === null;
  }
}

/**
 * The run Whisparr is still being sent, or null where none is.
 *
 * @param run the job the press started, as its status reads
 */
export function runningOf(press: RunPress, run: Run | null): MissingRun | null {
  if (press.kind === "inFlight") return press.sent;
  return press.kind === "answered" && run?.kind === "underWay" ? press.sent : null;
}

/** Why the last press started nothing, or else what its run left the cards not showing. */
export function runOutcome(
  press: RunPress,
  run: Run | null,
  names: ListNames,
): StatusOutcome | null {
  switch (press.kind) {
    case "atRest":
    case "inFlight":
      return null;
    case "refused":
      return {
        kind: "error",
        sentence: press.by === "setup" ? SETUP_INCOMPLETE_REFUSED : RUN_WAS_NOT_STARTED,
      };
    case "unanswered":
      return { kind: "error", sentence: RUN_WAS_NOT_STARTED };
    case "answered": {
      const { jobId, refusal } = press.answer;
      if (refusal !== "none") {
        return { kind: "error", sentence: reasonSentence({ kind: refusal }, names) };
      }
      if (jobId === null) return { kind: "error", sentence: RUN_WAS_NOT_STARTED };
      const result = unshownResult(run, press.sent.verb === "search");
      return result === null ? null : { kind: problemIn(result) ?? "muted", sentence: result.line };
    }
  }
}

/**
 * Whether `providerSceneId` is one the run is working through. What Whisparr ends up holding is read
 * when the run stops.
 *
 * A run over everything names no scene. It is known to cover a card only while the list on screen is
 * narrowed at least as far as the list the run was started over.
 *
 * @param shown the narrowing the card's page is drawn from
 */
export function runCovers(
  run: MissingRun | null,
  providerSceneId: string,
  shown: RunNarrowing,
): boolean {
  if (run === null) return false;
  if (run.kind === "scenes") return run.providerSceneIds.includes(providerSceneId);
  const { q, filters } = run.narrowing;
  return (
    (q === "" || q === shown.q) &&
    Object.entries(filters).every(([key, value]) => shown.filters[key] === value)
  );
}
