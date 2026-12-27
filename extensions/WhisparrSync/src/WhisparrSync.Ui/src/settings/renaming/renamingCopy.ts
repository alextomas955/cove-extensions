/** The sentences of the notice about the rename settings Cove turned off. */
import type { WhisparrRenamingView } from "../../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import { listWithAnd } from "../settingsCopy.ts";

export const RENAMER_NAMES_YOUR_FILES = "Renamer names your files";

/**
 * Which of Whisparr's settings Cove turned off, each named as Whisparr's own page labels it.
 *
 * @param turnedOff the settings Cove turned off, at least one of them
 */
export function renamingTurnedOff(
  turnedOff: Pick<
    WhisparrRenamingView,
    "renameScenesTurnedOff" | "renameMoviesTurnedOff" | "renameFoldersTurnedOff"
  >,
): string {
  const settings = [
    turnedOff.renameScenesTurnedOff ? "Rename Scenes" : null,
    turnedOff.renameMoviesTurnedOff ? "Rename Movies" : null,
    turnedOff.renameFoldersTurnedOff ? "Automatically Rename Folders and Files" : null,
  ].filter((setting) => setting !== null);
  return `Cove turned off ${listWithAnd(settings)} in Whisparr, so that only Renamer names files.`;
}

/** What a new download is called until Renamer, which may do nothing on its own, renames it. */
export const DOWNLOAD_KEEPS_ITS_RELEASE_NAME =
  "A new download keeps its release name until Renamer renames it.";

export const RENAMING_DISMISS = "Dismiss";

export const RENAMER_IS_OFF = "Renamer is off";

export const RENAMING_CAN_BE_TURNED_BACK_ON =
  "Cove turned off Whisparr's file renaming while Renamer was on. Turn it back on to give new downloads Whisparr's names.";

export const RENAMING_LEAVE_OFF = "Leave it off";

export const RENAMING_TURN_ON = "Turn on Whisparr's renaming";

export const RENAMING_IS_ON_AGAIN = "Whisparr's file renaming is on again.";

export const RENAMING_STAYS_OFF = "Whisparr's file renaming stays off.";

export const RENAMING_ALREADY_DECIDED =
  "This was already decided in another window, so nothing was changed. Whisparr's settings show if its file renaming is on.";

export const RENAMING_DISMISSED = "Notice dismissed.";

/** Renamer was turned on after the page was read, so neither answer to the offer applies. */
export const RENAMER_IS_ON_AGAIN = "Renamer is on again, so Whisparr's file renaming stays off.";
