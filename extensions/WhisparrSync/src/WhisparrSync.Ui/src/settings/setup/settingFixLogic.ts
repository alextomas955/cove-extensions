import type {
  SetupCheckItem,
  SetupCheckState,
  SetupSetting,
  SetupSettingRequest,
  SetupSettingResult,
} from "../../wire";
import type { Press } from "../../common/lib/pressLogic";
import { membersOf } from "../../common/lib/totalTableLogic";
import type { Outcome } from "../../common/ui/OutcomeLine";
import { CHANGE_NOT_TAKEN, hasFailed, requestFailure } from "../changeFailureLogic";
import { SETTING_FIX } from "./setupCopy";

export type FixPress = Press<{ body: SetupSettingRequest }, SetupSettingResult>;

export function fixableSetting({ reason }: SetupCheckItem): SetupSetting | null {
  return membersOf(SETTING_FIX).find((setting) => SETTING_FIX[setting].reason === reason) ?? null;
}

export function checkStateOf(
  setting: SetupSetting,
  items: readonly SetupCheckItem[],
): SetupCheckState | undefined {
  return items.find((item) => item.kind === SETTING_FIX[setting].check)?.state;
}

/**
 * A check that passes says the change landed, whatever answer was lost. After a refusal it means
 * that the user made the change in Whisparr, so nothing is said of it.
 */
export function fixOutcome(
  press: FixPress,
  items: readonly SetupCheckItem[],
): (Outcome & { readonly stillFails: boolean }) | null {
  if (press.kind === "atRest" || press.kind === "inFlight") return null;
  const { setting } = press.sent.body;
  const { done } = SETTING_FIX[setting];
  const stillFails = items.some((item) => fixableSetting(item) === setting);
  const state = checkStateOf(setting, items);
  // The renaming check still warns about other settings once this one is right.
  const passes = state === "passed" || (setting === "renameFolders" && state === "warning");
  const landed = { mark: "done", sentence: done, stillFails } as const;
  if (hasFailed(press)) {
    return passes ? landed : { mark: "problem", sentence: requestFailure(press), stillFails };
  }
  const { outcome } = press.answer;
  if (outcome === "refused" && passes) return null;
  if (outcome === "done" || passes) return landed;
  return { mark: "problem", sentence: CHANGE_NOT_TAKEN[outcome], stillFails };
}
