import type { DownloadRemovalResult, SceneDownload, WhisparrEntityState } from "../../wire";
import type { Outcome } from "../ui/OutcomeLine";
import { CHANGE_DID_NOT_FINISH, INSTANCE_HOLDS_NO_SUCH_ENTRY, PRESS_WAS_REFUSED } from "../ui/copy";
import {
  DOWNLOAD_GOES_ON,
  DOWNLOAD_REMOVED,
  NO_RUNNING_DOWNLOAD,
  REMOVAL_NOT_CONFIRMED,
} from "../ui/removeDownloadCopy";
import { removableIn } from "./downloads";
import type { Press } from "./press";
import { describeRefusal } from "./refusal";

export type RemovalPress<TSent> = Press<TSent, DownloadRemovalResult>;

interface SceneAfter {
  readonly state: WhisparrEntityState;
  readonly downloads: readonly SceneDownload[];
}

const problem = (sentence: string): Outcome => ({ mark: "problem", sentence });

/** @param after the scene as it was read again after the press, and null before that */
export function removalLine(
  press: RemovalPress<unknown>,
  after: SceneAfter | null,
): Outcome | null {
  switch (press.kind) {
    case "atRest":
    case "inFlight":
      return null;
    case "refused":
      return problem(PRESS_WAS_REFUSED[press.by]);
    case "unanswered":
      return after?.state === "unmonitored" && removableIn(after.downloads).length === 0
        ? null
        : problem(CHANGE_DID_NOT_FINISH);
    case "answered":
      return answeredLine(press.answer, after);
  }
}

function answeredLine(
  { outcome, refusal }: DownloadRemovalResult,
  after: SceneAfter | null,
): Outcome | null {
  if (outcome === "nothingChanged") {
    const sentence =
      refusal.kind === "whisparrHasNoEntryForScene"
        ? INSTANCE_HOLDS_NO_SUCH_ENTRY
        : describeRefusal(refusal, { kind: "scene", source: null }, "action");
    return sentence === null ? null : problem(sentence);
  }
  // The scene is monitored again since the removal, and each sentence below says that it is not.
  if (after?.state === "monitored") return null;
  switch (outcome) {
    case "removed":
      return { mark: "done", sentence: DOWNLOAD_REMOVED };
    case "noDownloadFound":
      return { mark: "info", sentence: NO_RUNNING_DOWNLOAD };
    case "notRemoved":
      return problem(
        refusal.kind === "didNotReachWhisparr" ||
          (after !== null && removableIn(after.downloads).length === 0)
          ? REMOVAL_NOT_CONFIRMED
          : DOWNLOAD_GOES_ON,
      );
  }
}
