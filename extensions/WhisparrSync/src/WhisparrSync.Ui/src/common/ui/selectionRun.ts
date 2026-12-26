/**
 * What a press on the Whisparr button of a selection bar does: it asks which row to carry out, then
 * hands the whole selection to one background run.
 *
 * The choice is an imperatively mounted overlay, because a selection-bar handler owns no React tree
 * and a browser confirm answers only yes or no. Leaving without choosing, and every refusal, answer
 * the cancelled result, so the host issues no request and shows no toast of its own.
 */
import type { HandlerResult } from "@cove-extensions/ui-shared";

import { announceWhenRunEnds } from "../lib/cardsChanged";
import { failedPressOf } from "../lib/pressLogic";
import { problemIn, runOf, startFailure, unshownResult } from "../lib/run";
import { setupStateOf, type SetupState } from "../lib/setupLogic";
import { whisparrSyncGetAccess, whisparrSyncGetSetupCheck, type LibraryCardKind } from "../../wire";
import type { ChoiceRow } from "./ChoiceOverlay";
import { noticeTextOf } from "./Notice";
import { chooseOverSelection, confirmOverSelection, stateOverSelection } from "./selectionPanel";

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

/**
 * Whether Cove shows the account its settings pages, so a sentence over the selection can link to
 * one. Read once for each press and passed to every panel of that press. An answer that did not
 * arrive gives no link.
 */
async function readCoveLinks(): Promise<boolean> {
  try {
    return (await whisparrSyncGetAccess({ throwOnError: true })).data.canOpenSettings;
  } catch {
    return false;
  }
}

/** One row over a selection, and what a press on it does. */
export interface SelectionRow extends ChoiceRow {
  /** The row and the selection it covers, heading its confirmation and its result. */
  readonly title: string;
  /** What its confirmation states, or null where it is sent on the first press. */
  readonly confirmation: string | null;
  /** True where Cove cannot undo what the row does. */
  readonly destructive: boolean;
  /** Whether its run only searches, which changes no card. */
  readonly isSearch: boolean;
  /** Asks Cove for the run over the whole selection. */
  readonly start: () => Promise<{ readonly data: { readonly jobId: string } }>;
}

/**
 * Offers `rows` over the selection and carries the chosen one out.
 *
 * @param rows the rows, given how many scenes one search may hold or null until the setup answered
 */
export async function runOverSelection(
  kind: LibraryCardKind,
  coveIds: readonly number[],
  rows: (maxSearched: number | null) => readonly SelectionRow[],
): Promise<HandlerResult> {
  const count = coveIds.length;
  const coveLinks = readCoveLinks();
  const row = await chooseOverSelection({ rows, count, kind, setup: readSetup(), coveLinks });
  if (row === null) return CANCELLED;

  const { label, title, confirmation: message, destructive } = row;
  if (message !== null && !(await confirmOverSelection({ label, title, message, destructive }))) {
    return CANCELLED;
  }

  let jobId: string;
  try {
    ({
      data: { jobId },
    } = await row.start());
  } catch (error) {
    // Nothing is rethrown. A HandlerResult carries no error member, so anything escaping here
    // reaches the host's own alert, which shows the answer's raw text. That text can be a full stack
    // trace, so only the status and the code of the answer choose the sentence.
    const text = noticeTextOf(startFailure(failedPressOf(null, error)).sentence);
    await stateOverSelection(count, "problem", text, coveLinks);
    return CANCELLED;
  }

  // Not awaited: awaiting it would hold the selection bar for the length of the run.
  void reportWhenRunEnds(row, kind, coveIds, jobId, coveLinks);
  return {};
}

/**
 * Repaints the selection's cards when the run ends, then states over them what there is to say of it.
 *
 * It is stated there because the host's Jobs button is gone by the time a short run ends. The cards
 * say which item, so the line names none. Nothing is said once the reader has moved to another page,
 * where those cards are not on screen.
 */
async function reportWhenRunEnds(
  { title, isSearch }: SelectionRow,
  kind: LibraryCardKind,
  coveIds: readonly number[],
  jobId: string,
  coveLinks: Promise<boolean>,
): Promise<void> {
  const page = window.location.href;
  const last = await announceWhenRunEnds(kind, coveIds, jobId);
  const result = unshownResult(runOf(last), isSearch);
  if (result === null || window.location.href !== page) return;
  await stateOverSelection(
    coveIds.length,
    problemIn(result) === null ? "info" : "problem",
    { title, body: result.line },
    coveLinks,
  );
}
