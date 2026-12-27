/**
 * A failed check about one Whisparr setting, with the button that changes it there. An account that
 * cannot change Whisparr, or a Whisparr that refused, gets the steps to do it by hand instead.
 */
import { HELPER_CLASS } from "@cove-extensions/ui-shared";

import type { SetupCheckItem, SetupSetting } from "../../wire";
import { useAccess } from "../../common/lib/useAccess";
import { SETUP_IS_BEING_CHECKED, WAITING_FOR_WHISPARR } from "../../common/ui/copy";
import { DisabledControl } from "../../common/ui/DisabledControl";
import { OutcomeLine } from "../../common/ui/OutcomeLine";
import { PlaceSentence } from "../../common/ui/PlaceSentence";
import { fixOutcome } from "./settingFixLogic";
import { SETUP_FAILURE, SETTING_FIX } from "../settingsCopy";
import { useKeptFocus } from "../useKeptFocus";
import type { UseSettingFix } from "./useSettingFix";

export function SettingFix({
  setting,
  items,
  checking,
  whisparrBase,
  fix,
}: Readonly<{
  setting: SetupSetting;
  items: readonly SetupCheckItem[];
  /** The checks are running again, and their answer would replace the one this change reads. */
  checking: boolean;
  /** Where a browser opens Whisparr, so a Whisparr page a sentence names is a link. */
  whisparrBase: string;
  fix: UseSettingFix;
}>) {
  const { canChange } = useAccess();
  const { press } = fix;
  const isThis = press.kind !== "atRest" && press.sent.body.setting === setting;
  const { reason, why, button } = SETTING_FIX[setting];
  const byHand =
    !canChange || (isThis && press.kind === "answered" && press.answer.outcome === "refused");
  const said = isThis ? fixOutcome(press, items) : null;
  const line = useKeptFocus(!canChange, said !== null);
  const waiting = press.kind === "inFlight" ? WAITING_FOR_WHISPARR : null;

  return (
    <>
      <p className={HELPER_CLASS}>
        {byHand ? (
          <PlaceSentence sentence={SETUP_FAILURE[reason]} whisparrBase={whisparrBase} coveLinks />
        ) : (
          why
        )}
      </p>
      {canChange ? (
        <div className="pt-1">
          <DisabledControl
            name={button}
            variant="ghost"
            reason={checking ? SETUP_IS_BEING_CHECKED : waiting}
            busy={isThis && press.kind === "inFlight"}
            onClick={() => {
              fix.fix(setting);
            }}
          />
        </div>
      ) : null}
      <div ref={line} tabIndex={-1} className="outline-none">
        <OutcomeLine
          kind={said?.kind ?? "muted"}
          sentence={said?.sentence ?? null}
          whisparrBase={whisparrBase}
          coveLinks
        />
      </div>
    </>
  );
}
