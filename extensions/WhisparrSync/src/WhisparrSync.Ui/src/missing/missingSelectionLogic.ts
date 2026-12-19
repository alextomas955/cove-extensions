/**
 * What the selection bar offers over a page of cards, and what it says when a run is refused
 * before it starts or leaves scenes unchanged.
 *
 * Every action answers a set drawn from the loaded page alone, so no gesture here reaches the
 * whole result set and no selection grows with the library.
 */
import type { BulkJobStatus, MissingBulkEnqueued } from "../wire";
import {
  DESELECT_ALL,
  INVERT_SELECTION,
  RUN_WAS_NOT_STARTED,
  SELECT_ALL,
  selectionRunFailed,
} from "../common/ui/copy";
import { describeGridState, fillNames } from "./missingStatesLogic";

type SelectionActionKey = "selectAll" | "selectNone" | "invert";

export interface SelectionAction {
  readonly key: SelectionActionKey;
  readonly label: string;
  /**
   * The binding id Cove's own list page registers this gesture under. The same id resolves
   * through the active preset, so a gesture rebound elsewhere in Cove is rebound here too.
   */
  readonly shortcutId: string;
  readonly keys: string;
  /** Exactly what would be ticked afterwards, drawn from the loaded page alone. */
  readonly resulting: readonly string[];
}

/**
 * The three gestures, each carrying the selection it would produce.
 *
 * @param loadedPageIds the scenes currently on screen, in the order they are drawn
 */
export function selectionActionsFor(
  loadedPageIds: readonly string[],
  selected: ReadonlySet<string>,
): readonly SelectionAction[] {
  return [
    {
      key: "selectAll",
      label: SELECT_ALL,
      shortcutId: "list.select.all",
      keys: "s a",
      resulting: [...loadedPageIds],
    },
    {
      key: "invert",
      label: INVERT_SELECTION,
      shortcutId: "list.select.invert",
      keys: "s i",
      resulting: loadedPageIds.filter((id) => !selected.has(id)),
    },
    {
      key: "selectNone",
      label: DESELECT_ALL,
      shortcutId: "list.select.none",
      keys: "s n",
      resulting: [],
    },
  ];
}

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
 * The line under the selection bar: why the last press started nothing, or else what the last run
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
