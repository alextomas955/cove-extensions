import type { StuckDownload, StuckImportProgress, StuckImportResult } from "../../wire";
import type { Press } from "../../common/lib/press";
import { describeRefusal } from "../../common/lib/refusal";
import { hasFailed, requestFailure } from "../changeFailure";
import {
  STUCK_CHANGED,
  STUCK_FILE_NOT_READ,
  STUCK_NOT_IMPORTED,
  STUCK_SCENE_HAS_FILE,
  STUCK_SEVERAL_FILES,
  stuckFileRefused,
} from "./stuckCopy";

/**
 * Every row keeps its place when the list is read again, also after its download left the list. So no
 * other row moves under a pointer that is on its way to Import.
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
  /** `final` is a refusal that a second press cannot change. */
  | { readonly kind: "refused"; readonly sentence: string; readonly final: boolean };

export const wasTaken = (press: Press<unknown, StuckImportResult>): boolean =>
  press.kind === "answered" &&
  (press.answer.outcome === "sent" || press.answer.outcome === "alreadyImporting");

export function rowState(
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
    case "notSent": {
      const sentence = describeRefusal(
        { kind: refusal },
        { kind: "scene", source: null },
        "action",
      );
      return sentence === null ? { kind: "open" } : refused(sentence);
    }
  }
}

function refused(sentence: string, final = false): RowState {
  return { kind: "refused", sentence, final };
}
