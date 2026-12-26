/** What the tab says when a run is refused before it starts or leaves a scene unchanged. */
import type { MissingBulkEnqueued } from "../wire";
import type { RunReport } from "../common/lib/runReport";
import { RUN_WAS_NOT_STARTED } from "../common/ui/copy";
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

/**
 * The answer to the selection buttons: why the last press started nothing, or else what the last run
 * reported.
 */
export function selectionReport(
  outcome: SelectionOutcome,
  runReport: RunReport | null,
  provider: string,
  entityName: string,
): RunReport | null {
  return outcome.kind === "refused"
    ? { tone: "problem", line: fillNames(outcome.sentence, provider, entityName) }
    : runReport;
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
