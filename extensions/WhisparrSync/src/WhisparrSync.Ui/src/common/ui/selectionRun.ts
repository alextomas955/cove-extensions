/**
 * Leaving without choosing, and every refusal, answers the cancelled result, so Cove shows no toast
 * of its own.
 */
import { askToConfirm, type HandlerResult } from "@cove-extensions/ui-shared";

import { announceWhenRunEnds } from "../lib/cardsChanged";
import { failedPressOf } from "../lib/pressLogic";
import { runOf, startFailure } from "../lib/run";
import { stateSelectionResult } from "../lib/selectionResultStore";
import { setupStateOf, type ReadySetup, type SetupState } from "../lib/setupLogic";
import { whisparrSyncGetAccess, whisparrSyncGetSetupCheck, type LibraryCardKind } from "../../wire";
import type { ChoiceRow } from "./ChoiceOverlay";
import { noticeTextOf } from "./Notice";
import { chooseOverSelection, stateProblemOverSelection } from "./selectionPanel";

const CANCELLED = { cancelled: true } as const;

/** Read once per press, because a selection handler owns no React tree to hold a query in. */
async function readSetup(): Promise<SetupState> {
  try {
    const { data } = await whisparrSyncGetSetupCheck({ throwOnError: true });
    return setupStateOf(data, null);
  } catch (error) {
    return setupStateOf(undefined, error);
  }
}

/** An answer that did not arrive gives no link. */
async function readCoveLinks(): Promise<boolean> {
  try {
    return (await whisparrSyncGetAccess({ throwOnError: true })).data.canOpenSettings;
  } catch {
    return false;
  }
}

export interface SelectionRow extends ChoiceRow {
  /** Heads the confirmation and the result. */
  readonly title: string;
  /** Null where the first press sends it. */
  readonly confirmation: string | null;
  readonly destructive: boolean;
  readonly start: () => Promise<{ readonly data: { readonly jobId: string } }>;
}

/** @param rows given null until the setup has answered */
export async function runOverSelection(
  kind: LibraryCardKind,
  coveIds: readonly number[],
  rows: (setup: ReadySetup | null) => readonly SelectionRow[],
): Promise<HandlerResult> {
  const count = coveIds.length;
  const coveLinks = readCoveLinks();
  const row = await chooseOverSelection({ rows, count, kind, setup: readSetup(), coveLinks });
  if (row === null) return CANCELLED;

  const { label, title, confirmation: message, destructive } = row;
  if (
    message !== null &&
    !(await askToConfirm({ title, message, confirmLabel: label, destructive }))
  ) {
    return CANCELLED;
  }

  stateSelectionResult(null);
  let jobId: string;
  try {
    ({
      data: { jobId },
    } = await row.start());
  } catch (error) {
    // Nothing is rethrown. A HandlerResult carries no error member, so an error that escapes
    // reaches Cove's own alert, which shows the raw text of the answer and can be a stack trace.
    const text = noticeTextOf(startFailure(failedPressOf(null, error)).sentence);
    await stateProblemOverSelection(count, text, coveLinks);
    return CANCELLED;
  }

  // Not awaited: awaiting it would hold the selection bar for the length of the run.
  void reportWhenRunEnds(title, kind, coveIds, jobId);
  return {};
}

async function reportWhenRunEnds(
  title: string,
  kind: LibraryCardKind,
  coveIds: readonly number[],
  jobId: string,
): Promise<void> {
  const page = window.location.pathname;
  const run = runOf(await announceWhenRunEnds(kind, coveIds, jobId));
  if (run.kind !== "underWay") stateSelectionResult({ kind, page, title, run });
}
