/**
 * A failed check about one Whisparr setting, with the button that changes it there. An account that
 * cannot change Whisparr, or a Whisparr that refused, gets the steps to do it by hand instead.
 */
import { HELPER_CLASS } from "@cove-extensions/ui-shared";

import type { SetupCheckItem, SetupSetting } from "../wire";
import { useKeptFocus } from "../common/lib/useKeptFocus";
import { useCanChangeWhisparr } from "../common/lib/useSetupReadiness";
import { SETUP_FAILURE, SETUP_IS_BEING_CHECKED, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { fixOutcome } from "./settingFixLogic";
import { SETTING_FIX } from "./settingsCopy";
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
  const canChange = useCanChangeWhisparr();
  const answered = fix.answered?.setting === setting ? fix.answered : null;
  const { reason, why, button } = SETTING_FIX[setting];
  const byHand = !canChange || answered?.outcome === "refused";
  const said = answered === null ? null : fixOutcome(answered, items);
  const line = useKeptFocus(!canChange, said !== null);
  const waiting = fix.fixing === null ? null : WAITING_FOR_WHISPARR;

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
            busy={fix.fixing === setting}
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
