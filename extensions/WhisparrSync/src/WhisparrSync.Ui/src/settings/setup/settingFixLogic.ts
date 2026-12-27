/** Pure rules for the setup checks Cove can settle by changing one Whisparr setting. */
import type {
  SetupCheckItem,
  SetupCheckState,
  SetupSetting,
  SetupSettingRequest,
  SetupSettingResult,
} from "../../wire";
import type { Press } from "../../common/lib/pressLogic";
import { membersOf } from "../../common/lib/totalTableLogic";
import type { StatusOutcome } from "../../common/ui/OutcomeLine";
import { CHANGE_NOT_TAKEN, hasFailed, requestFailure } from "../changeFailureLogic";
import { SETTING_FIX } from "../settingsCopy";

export type FixPress = Press<{ body: SetupSettingRequest }, SetupSettingResult>;

/** The Whisparr setting Cove can change to settle a check, or null where it cannot settle it. */
export function fixableSetting({ reason }: SetupCheckItem): SetupSetting | null {
  return membersOf(SETTING_FIX).find((setting) => SETTING_FIX[setting].reason === reason) ?? null;
}

/** Where the check a setting settles stands, or undefined where `items` does not list it. */
export function checkStateOf(
  setting: SetupSetting,
  items: readonly SetupCheckItem[],
): SetupCheckState | undefined {
  return items.find((item) => item.kind === SETTING_FIX[setting].check)?.state;
}

/**
 * What to say of the last change, and whether the failed check is still there to say it in.
 *
 * A check that passes says the change landed, whatever answer was lost. After a refusal it says the
 * person made the change in Whisparr, so nothing is said of it.
 */
export function fixOutcome(
  press: FixPress,
  items: readonly SetupCheckItem[],
): (StatusOutcome & { readonly stillFails: boolean }) | null {
  if (press.kind === "atRest" || press.kind === "inFlight") return null;
  const { setting } = press.sent.body;
  const { done } = SETTING_FIX[setting];
  const stillFails = items.some((item) => fixableSetting(item) === setting);
  const state = checkStateOf(setting, items);
  const passes = state === "passed" || state === "warning";
  const landed = { kind: "success", sentence: done, stillFails } as const;
  if (hasFailed(press)) {
    return passes ? landed : { kind: "error", sentence: requestFailure(press), stillFails };
  }
  const { outcome } = press.answer;
  if (outcome === "refused" && passes) return null;
  if (outcome === "done" || passes) return landed;
  return { kind: "error", sentence: CHANGE_NOT_TAKEN[outcome], stillFails };
}
