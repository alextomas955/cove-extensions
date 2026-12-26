/**
 * What Cove turned off in Whisparr so that only Renamer names files, and once Renamer is off, the
 * offer to turn it back on.
 *
 * The line under the box outlives it, because a decision that was carried out takes the box away.
 */
import { useId } from "react";
import type { StatusKind } from "@cove-extensions/ui-shared";

import type { RenamingAction, WhisparrRenamingView } from "../wire";
import { useCanChangeWhisparr } from "../common/lib/useSetupReadiness";
import { useKeptFocus } from "../common/lib/useKeptFocus";
import { WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { NOTICE_TITLE_CLASS, NoticeBox } from "../common/ui/NoticeBox";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { CHANGE_NOT_TAKEN, requestFailure } from "./changeFailureLogic";
import { renamingNotice } from "./renamingLogic";
import {
  DOWNLOAD_KEEPS_ITS_RELEASE_NAME,
  RENAMER_IS_OFF,
  RENAMER_IS_ON_AGAIN,
  RENAMER_NAMES_YOUR_FILES,
  RENAMING_ALREADY_DECIDED,
  RENAMING_CAN_BE_TURNED_BACK_ON,
  RENAMING_DISMISS,
  RENAMING_DISMISSED,
  RENAMING_IS_ON_AGAIN,
  RENAMING_LEAVE_OFF,
  RENAMING_STAYS_OFF,
  RENAMING_TURN_ON,
  renamingTurnedOff,
} from "./settingsCopy";
import { useRenamingAction, type UseRenamingAction } from "./useRenamingAction";

export function RenamingNotice({
  renaming,
  connectionReason,
  whisparrBase,
}: Readonly<{
  /** Null before any setup reading has answered. */
  renaming: WhisparrRenamingView | null;
  /** Why Whisparr cannot be asked for a change, or null. */
  connectionReason: string | null;
  /** Where a browser opens Whisparr, so a Whisparr page a sentence names is a link. */
  whisparrBase: string;
}>) {
  const titleId = useId();
  const canChange = useCanChangeWhisparr();
  const action = useRenamingAction();
  const notice = renamingNotice(renaming);
  const said = outcomeOf(action, notice);

  // The pressed button goes with the box.
  const wrapper = useKeptFocus(notice === null, said !== null);

  // Kept while an action is on its way, so the live region is there before its answer.
  if (renaming === null || (notice === null && said === null && action.acting === null))
    return null;

  const control = (
    does: RenamingAction,
    name: string,
    variant: "primary" | "ghost",
    blocked: string | null = null,
  ) => (
    <DisabledControl
      name={name}
      variant={variant}
      reason={action.acting === null ? blocked : WAITING_FOR_WHISPARR}
      busy={action.acting === does}
      className="min-h-10 justify-center"
      onClick={() => {
        action.act(does);
      }}
    />
  );
  const offers = notice === "offer";

  return (
    <div ref={wrapper} tabIndex={-1} className="outline-none">
      {notice === null ? null : (
        <NoticeBox
          titleId={titleId}
          text={
            <>
              <h3 id={titleId} className={NOTICE_TITLE_CLASS}>
                {offers ? RENAMER_IS_OFF : RENAMER_NAMES_YOUR_FILES}
              </h3>
              <p>{offers ? RENAMING_CAN_BE_TURNED_BACK_ON : renamingTurnedOff(renaming)}</p>
              {offers ? null : <p>{DOWNLOAD_KEEPS_ITS_RELEASE_NAME}</p>}
            </>
          }
        >
          {canChange ? (
            <div className="flex shrink-0 flex-col gap-2 sm:flex-row">
              {offers ? (
                <>
                  {control("leaveOff", RENAMING_LEAVE_OFF, "ghost")}
                  {control("turnBackOn", RENAMING_TURN_ON, "primary", connectionReason)}
                </>
              ) : (
                control("acknowledge", RENAMING_DISMISS, "ghost")
              )}
            </div>
          ) : null}
        </NoticeBox>
      )}
      <OutcomeLine
        kind={said?.kind ?? "muted"}
        sentence={said?.sentence ?? null}
        whisparrBase={whisparrBase}
        className={notice === null || said === null ? undefined : "mt-2"}
        coveLinks
      />
    </div>
  );
}

function outcomeOf(
  { acting, answered, error }: UseRenamingAction,
  notice: ReturnType<typeof renamingNotice>,
): { kind: StatusKind; sentence: string } | null {
  if (acting !== null) return null;
  if (error !== null) {
    return { kind: "error", sentence: requestFailure(error) };
  }
  switch (answered?.outcome) {
    case undefined:
      return null;
    case "renamerActive":
      return { kind: "warning", sentence: RENAMER_IS_ON_AGAIN };
    case "nothingTurnedOff":
      return { kind: "warning", sentence: RENAMING_ALREADY_DECIDED };
    case "notAnswered":
    case "refused":
      return { kind: "error", sentence: CHANGE_NOT_TAKEN[answered.outcome] };
    case "done":
      // Under a later offer it would seem to speak of that one.
      return answered.action === "acknowledge" && notice !== null ? null : DONE[answered.action];
  }
}

const DONE: Record<RenamingAction, { kind: StatusKind; sentence: string }> = {
  acknowledge: { kind: "muted", sentence: RENAMING_DISMISSED },
  leaveOff: { kind: "muted", sentence: RENAMING_STAYS_OFF },
  turnBackOn: { kind: "success", sentence: RENAMING_IS_ON_AGAIN },
};
