import type {
  RefusalKind,
  StuckDownload,
  StuckImportProgress,
  StuckImportResult,
  StuckRejectResult,
} from "../../wire";
import type { Press } from "../../common/lib/press";
import { describeRefusal } from "../../common/lib/refusal";
import { hasFailed, requestFailure } from "../changeFailure";
import {
  STUCK_CHANGED,
  STUCK_FILE_NOT_READ,
  STUCK_NOT_IMPORTED,
  STUCK_REJECT_NO_RECORD,
  STUCK_REJECT_NOT_ANSWERED,
  STUCK_REJECT_WHILE_IMPORTING,
  STUCK_SCENE_HAS_FILE,
  STUCK_SEVERAL_FILES,
  stuckFileRefused,
} from "./stuckCopy";

/**
 * Every row keeps its place when the list is read again, also after its download left the list. So no
 * other row moves under a pointer that is on its way to a button.
 */
export function mergeRows(
  shown: readonly StuckDownload[],
  read: readonly StuckDownload[],
): StuckDownload[] {
  const byId = new Map(read.map((row) => [row.downloadId, row]));
  const places = new Set(shown.map((row) => row.downloadId));
  return [
    ...shown.map((row) => byId.get(row.downloadId) ?? row),
    ...read.filter((row) => !places.has(row.downloadId)),
  ];
}

export type RowState =
  | { readonly kind: "open" }
  | { readonly kind: "importing" }
  | { readonly kind: "imported" }
  | { readonly kind: "rejecting" }
  | { readonly kind: "rejected"; readonly filesDeleted: boolean }
  /** `final` is a refusal that a second press cannot change. */
  | { readonly kind: "refused"; readonly sentence: string; readonly final: boolean };

export const wasTaken = (press: Press<unknown, StuckImportResult>): boolean =>
  press.kind === "answered" &&
  (press.answer.outcome === "sent" || press.answer.outcome === "alreadyImporting");

export function importState(
  press: Press<unknown, StuckImportResult>,
  progress: StuckImportProgress | undefined,
): RowState {
  if (hasFailed(press)) return refused(requestFailure(press));
  if (press.kind === "atRest") return { kind: "open" };
  if (press.kind === "inFlight") return { kind: "importing" };
  const { outcome, refusal, objection } = press.answer;
  switch (outcome) {
    case "sent":
      if (progress?.state === "imported") return { kind: "imported" };
      return progress?.state === "notImported"
        ? refused(STUCK_NOT_IMPORTED)
        : { kind: "importing" };
    // It can be the import of another download for the same scene, so its end says nothing of this one.
    case "alreadyImporting":
      if (progress?.state === "imported") return refused(STUCK_SCENE_HAS_FILE, true);
      return progress?.state === "notImported" ? { kind: "open" } : { kind: "importing" };
    case "noLongerWaiting":
      return refused(STUCK_CHANGED);
    case "severalFiles":
      return refused(STUCK_SEVERAL_FILES, true);
    case "sceneHasFile":
      return refused(STUCK_SCENE_HAS_FILE, true);
    case "whisparrObjects":
      return refused(stuckFileRefused(objection), true);
    case "fileNotRead":
      return refused(STUCK_FILE_NOT_READ);
    case "notSent":
      return refusedFor(refusal);
  }
}

export interface RejectAsk {
  readonly heldId: number;
  readonly deleteFiles: boolean;
}

export function rejectState(
  press: Exclude<Press<RejectAsk, StuckRejectResult>, { kind: "atRest" }>,
): RowState {
  if (hasFailed(press)) return refused(requestFailure(press));
  if (press.kind === "inFlight") return { kind: "rejecting" };
  switch (press.answer.outcome) {
    case "rejected":
      return { kind: "rejected", filesDeleted: press.sent.deleteFiles };
    case "noLongerWaiting":
      return refused(STUCK_CHANGED);
    case "importing":
      return refused(STUCK_REJECT_WHILE_IMPORTING);
    case "noRecord":
      return refused(STUCK_REJECT_NO_RECORD);
    case "notRejected":
      return press.answer.refusal === "instanceDidNotReportTheChange"
        ? refused(STUCK_REJECT_NOT_ANSWERED)
        : refusedFor(press.answer.refusal);
  }
}

function refusedFor(kind: RefusalKind): RowState {
  const sentence = describeRefusal({ kind }, { kind: "scene", source: null }, "action");
  return sentence === null ? { kind: "open" } : refused(sentence);
}

function refused(sentence: string, final = false): RowState {
  return { kind: "refused", sentence, final };
}
