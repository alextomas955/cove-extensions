import type { JobEnqueued, MissingBulkVerb } from "../wire";
import type { Press } from "../common/lib/pressLogic";
import { problemIn, startFailure, unshownResult, type Run } from "../common/lib/run";
import type { Outcome } from "../common/ui/OutcomeLine";
import type { MissingView } from "./missingUrlLogic";

export type RunNarrowing = Pick<MissingView, "q" | "filters">;

/** Neither downloads by itself. */
export type MarkAllVerb = Extract<MissingBulkVerb, "monitor" | "unmonitor">;

/** Names the scenes it covers, or the narrowing whose every scene it covers. */
export type MissingRun =
  | {
      readonly kind: "scenes";
      readonly verb: MissingBulkVerb;
      readonly providerSceneIds: readonly string[];
    }
  | { readonly kind: "everything"; readonly verb: MarkAllVerb; readonly narrowing: RunNarrowing };

export type RunPress = Press<MissingRun, JobEnqueued>;

export function startedNothing(press: RunPress): boolean {
  switch (press.kind) {
    case "atRest":
    case "inFlight":
    case "answered":
      return false;
    case "refused":
    case "unanswered":
      return true;
  }
}

/**
 * @param run the job the press started, as its status reads
 * @returns null where no run is under way
 */
export function runningOf(press: RunPress, run: Run | null): MissingRun | null {
  if (press.kind === "inFlight") return press.sent;
  return press.kind === "answered" && run?.kind === "underWay" ? press.sent : null;
}

export function runOutcome(press: RunPress, run: Run | null): Outcome | null {
  switch (press.kind) {
    case "atRest":
    case "inFlight":
      return null;
    case "refused":
    case "unanswered":
      return startFailure(press);
    case "answered": {
      const result = unshownResult(run, press.sent.verb === "search");
      return result === null ? null : { mark: problemIn(result) ?? "info", sentence: result.line };
    }
  }
}

/**
 * A run over the whole list names no scene. It is known to cover a card only while the list on
 * screen is narrowed at least as far as the list the run was started over.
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
