import type {
  RenamingAction,
  RenamingActionRequest,
  RenamingActionResult,
  WhisparrRenamingView,
} from "../../wire";
import type { Press } from "../../common/lib/pressLogic";
import type { StatusOutcome } from "../../common/ui/OutcomeLine";
import { CHANGE_NOT_TAKEN, hasFailed, requestFailure } from "../changeFailureLogic";
import {
  RENAMER_IS_ON_AGAIN,
  RENAMING_ALREADY_DECIDED,
  RENAMING_DISMISSED,
  RENAMING_IS_ON_AGAIN,
  RENAMING_STAYS_OFF,
} from "./renamingCopy";

export type RenamingPress = Press<{ body: RenamingActionRequest }, RenamingActionResult>;

/**
 * `renamerNames` while Renamer is active, `offer` once it is off and the settings can be turned
 * back on, or null where there is nothing to tell the user.
 */
export function renamingNotice(
  renaming: WhisparrRenamingView | null,
): "renamerNames" | "offer" | null {
  if (renaming === null) return null;
  const naming = renaming.renameMoviesTurnedOff || renaming.renameScenesTurnedOff;
  if (renaming.renamerActive) {
    const owed = naming || renaming.renameFoldersTurnedOff;
    return owed && !renaming.acknowledged ? "renamerNames" : null;
  }
  // The folder setting alone is never offered back, because setup fails while it is on.
  return naming ? "offer" : null;
}

const DONE: Record<RenamingAction, StatusOutcome> = {
  acknowledge: { kind: "muted", sentence: RENAMING_DISMISSED },
  leaveOff: { kind: "muted", sentence: RENAMING_STAYS_OFF },
  turnBackOn: { kind: "success", sentence: RENAMING_IS_ON_AGAIN },
};

export function renamingOutcome(
  press: RenamingPress,
  notice: ReturnType<typeof renamingNotice>,
): StatusOutcome | null {
  if (hasFailed(press)) return { kind: "error", sentence: requestFailure(press) };
  if (press.kind !== "answered") return null;
  const { action } = press.sent.body;
  const { outcome } = press.answer;
  switch (outcome) {
    case "renamerActive":
      return { kind: "warning", sentence: RENAMER_IS_ON_AGAIN };
    case "nothingTurnedOff":
      return { kind: "warning", sentence: RENAMING_ALREADY_DECIDED };
    case "notAnswered":
    case "refused":
      return { kind: "error", sentence: CHANGE_NOT_TAKEN[outcome] };
    case "done":
      // Under a later offer it would seem to be about that one.
      return action === "acknowledge" && notice !== null ? null : DONE[action];
  }
}
