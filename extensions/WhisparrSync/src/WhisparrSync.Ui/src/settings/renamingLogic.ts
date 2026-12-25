/**
 * Which notice Cove owes the person about the rename settings it turned off in Whisparr.
 *
 * Relative imports only, so this module runs with no environment.
 */
import type { WhisparrRenamingView } from "../wire";

/**
 * `renamerNames` while Renamer is active and the person has not dismissed the notice, `offer` once
 * Renamer is off and the settings can be turned back on, or null where nothing is owed. Nothing is
 * said while Cove cannot tell whether Renamer is active, because either notice would claim it.
 */
export function renamingNotice(
  renaming: WhisparrRenamingView | null,
): "renamerNames" | "offer" | null {
  if (renaming === null) return null;
  if (!renaming.renameMoviesTurnedOff && !renaming.renameScenesTurnedOff) return null;
  if (renaming.renamerActive === true) return renaming.acknowledged ? null : "renamerNames";
  return renaming.renamerActive === false ? "offer" : null;
}
