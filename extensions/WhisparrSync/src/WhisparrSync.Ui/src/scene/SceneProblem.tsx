/** A problem the scene tab states, with a way to read the scene again where that can help. */
import { DisabledControl } from "../common/ui/DisabledControl";
import { Notice, noticeTextOf } from "../common/ui/Notice";
import { TRY_AGAIN } from "../common/ui/copy";

export function SceneProblem({
  reason,
  onTryAgain = null,
}: Readonly<{
  reason: string;
  /** Null where a new read would answer the same. */
  onTryAgain?: (() => void) | null;
}>) {
  return (
    <Notice tone="problem" text={noticeTextOf(reason)}>
      {onTryAgain !== null && (
        <DisabledControl name={TRY_AGAIN} reason={null} onClick={onTryAgain} variant="ghost" fill />
      )}
    </Notice>
  );
}
