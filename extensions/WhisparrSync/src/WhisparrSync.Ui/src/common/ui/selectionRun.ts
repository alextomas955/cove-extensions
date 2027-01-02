/**
 * Leaving without choosing, and every refusal, answers the cancelled result, so Cove shows no toast
 * of its own.
 */
import { askToConfirm, type HandlerResult } from "@cove-extensions/ui-shared";

import { announceWhenRunEnds } from "../lib/cardsChanged";
import { failedPressOf } from "../lib/press";
import { runOf, startFailure, type FollowedJob } from "../lib/run";
import {
  forgetSearchHeldBack,
  stateSelectionProgress,
  stateSelectionResult,
} from "../lib/selectionResultStore";
import { pausedIn, setupStateOf, type ReadySetup, type SetupState } from "../lib/setupState";
import { canResumeDownloads } from "../lib/useAccess";
import { whisparrSyncGetAccess, whisparrSyncGetSetupCheck, type LibraryCardKind } from "../../wire";
import type { ChoiceRow } from "./ChoiceOverlay";
import { searchWhilePaused } from "./copy";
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
async function readAccess(): Promise<{ readonly links: boolean; readonly canResume: boolean }> {
  try {
    const { data } = await whisparrSyncGetAccess({ throwOnError: true });
    return { links: data.canOpenSettings, canResume: canResumeDownloads(data) };
  } catch {
    return { links: false, canResume: false };
  }
}

export interface SelectionRow extends ChoiceRow {
  /** Heads the confirmation and the result. */
  readonly title: string;
  /**
   * The text of Cove's own question, or what asks another one. Null where the first press sends it.
   */
  readonly confirmation: string | (() => Promise<boolean>) | null;
  /** True for a search, which is neither confirmed nor sent while downloads are paused. */
  readonly searches?: boolean;
  /** True for a run that is stated while it goes on. Any other is stated once it is over. */
  readonly statesProgress?: boolean;
  readonly start: () => Promise<{ readonly data: { readonly jobId: string } }>;
}

/** @param rows given null until the setup has answered */
export async function runOverSelection(
  kind: LibraryCardKind,
  coveIds: readonly number[],
  rows: (setup: ReadySetup | null) => readonly SelectionRow[],
): Promise<HandlerResult> {
  const count = coveIds.length;
  const access = readAccess();
  const coveLinks = access.then(({ links }) => links);
  const setup = readSetup();
  const row = await chooseOverSelection({ rows, count, kind, setup, coveLinks });
  if (row === null) return CANCELLED;

  if (row.searches === true && pausedIn(await setup)) {
    const page = window.location.pathname;
    const line = searchWhilePaused((await access).canResume);
    const run = { kind: "stopped", cancelled: false, line } as const;
    stateSelectionResult({ kind, page, title: row.title, run, searchHeldBack: true });
    return {};
  }
  if (row.searches === true) forgetSearchHeldBack();
  if (!(await isConfirmed(row))) return CANCELLED;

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
  void reportRun(row, kind, coveIds, jobId);
  return {};
}

async function isConfirmed({ label, title, confirmation }: SelectionRow): Promise<boolean> {
  if (typeof confirmation !== "string") return (await confirmation?.()) ?? true;
  return askToConfirm({ title, message: confirmation, confirmLabel: label, destructive: false });
}

/** The newest run that is stated while it goes on, so two at once do not take turns on one line. */
let statedJob: string | null = null;

async function reportRun(
  { title, statesProgress }: SelectionRow,
  kind: LibraryCardKind,
  coveIds: readonly number[],
  jobId: string,
): Promise<void> {
  const page = window.location.pathname;
  const resultOf = (job: FollowedJob | null) => ({ kind, page, title, run: runOf(job) });
  if (statesProgress === true) statedJob = jobId;
  const last = await announceWhenRunEnds(kind, coveIds, jobId, (job) => {
    if (jobId === statedJob) stateSelectionProgress(resultOf(job));
  });
  stateSelectionResult(resultOf(last));
}
