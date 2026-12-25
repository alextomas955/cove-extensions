/** What the tab says when a run is refused before it starts or leaves scenes unchanged. */
import type { BulkJobStatus, MissingBulkEnqueued } from "../wire";
import { RUN_WAS_NOT_STARTED, selectionRunFailed } from "../common/ui/copy";
import { describeGridState, fillNames } from "./missingStatesLogic";

/**
 * Carries an outcome and no scene identifiers, so nothing here grows with the page. A refusal's
 * sentence may still hold the `{provider}` and `{entity}` slots `fillNames` fills.
 */
export type SelectionOutcome =
  | { readonly kind: "atRest" }
  | { readonly kind: "inFlight" }
  | { readonly kind: "started"; readonly jobId: string }
  | { readonly kind: "refused"; readonly sentence: string };

export const SELECTION_AT_REST: SelectionOutcome = { kind: "atRest" };

/** How many of the scenes a finished run was given it left unchanged. Never zero. */
export interface RunRefusals {
  readonly refused: number;
  readonly total: number;
  /** The job's own summary, or null where it wrote none. */
  readonly summary: string | null;
}

/** What a finished run left unchanged, or null where it changed every scene it was given. */
export function runRefusalsOf(status: BulkJobStatus): RunRefusals | null {
  const refused = status.entitiesRefused ?? 0;
  return refused === 0
    ? null
    : { refused, total: status.entitiesTotal ?? refused, summary: status.summary };
}

/**
 * The answer to the selection buttons: why the last press started nothing, or else what the last run
 * left unchanged.
 */
export function selectionOutcomeLine(
  outcome: SelectionOutcome,
  runRefusals: RunRefusals | null,
  provider: string,
  entityName: string,
): string | null {
  if (outcome.kind === "refused") return fillNames(outcome.sentence, provider, entityName);
  if (runRefusals === null) return null;
  const { refused, total, summary } = runRefusals;
  return summary ?? selectionRunFailed(refused, total);
}

/**
 * What the enqueue answered, as one outcome. The route answers a job id with no refusal, or a
 * refusal with no job id. A refusal states the same sentence the grid states for it.
 */
export function selectionOutcomeIn(answer: MissingBulkEnqueued): SelectionOutcome {
  if (answer.refusal !== "none") {
    return { kind: "refused", sentence: describeGridState(answer.refusal).sentence };
  }
  return answer.jobId === null
    ? { kind: "refused", sentence: RUN_WAS_NOT_STARTED }
    : { kind: "started", jobId: answer.jobId };
}
