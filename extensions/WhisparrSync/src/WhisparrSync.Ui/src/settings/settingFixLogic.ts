/** Pure rules for the setup checks Cove can settle by changing one Whisparr setting. */
import type { SettingChangeOutcome, SetupCheckItem, SetupSetting } from "../wire";
import { CHANGE_NOT_TAKEN, requestFailure } from "./changeFailureLogic";
import { SETTING_FIX } from "./settingsCopy";

export interface FixAnswer {
  readonly setting: SetupSetting;
  /** Null where Cove did not answer or refused, which `error` says. */
  readonly outcome: SettingChangeOutcome | null;
  readonly error: unknown;
}

/** The Whisparr setting Cove can change to settle a check, or null where it cannot settle it. */
export function fixableSetting(item: SetupCheckItem): SetupSetting | null {
  if (item.reason === "renameFoldersOn") return "renameFolders";
  return item.reason === "hardLinksOff" ? "hardLinks" : null;
}

/**
 * What to say of the last change, and whether the failed check is still there to say it in.
 *
 * A check that passes says the change landed, whatever answer was lost. After a refusal it says the
 * person made the change in Whisparr, so nothing is said of it.
 */
export function fixOutcome(
  { setting, outcome, error }: FixAnswer,
  items: readonly SetupCheckItem[],
): { kind: "success" | "error"; sentence: string; stillFails: boolean } | null {
  const { check, done } = SETTING_FIX[setting];
  const stillFails = items.some((item) => fixableSetting(item) === setting);
  const passes = items.some(
    (item) => item.kind === check && (item.state === "passed" || item.state === "warning"),
  );
  if (outcome === "refused" && passes) return null;
  if (outcome === "done" || passes) return { kind: "success", sentence: done, stillFails };
  return {
    kind: "error",
    sentence: outcome === null ? requestFailure(error) : CHANGE_NOT_TAKEN[outcome],
    stillFails,
  };
}
