import { StatusText } from "@cove-extensions/ui-shared";

import { AsyncRegion } from "../../common/ui/AsyncRegion";
import { RefusalNotice } from "../../common/ui/RefusalNotice";
import { deriveAsyncRegionState } from "../../common/ui/asyncRegionLogic";
import { READ_IS_STALE } from "../../common/ui/copy";
import { LESS_PRIVATE_FORM_NOTE, WEBHOOK_STATUS_NOT_READ } from "./webhookCopy";
import {
  describeRegistration,
  registrationRead,
  shouldShowLessPrivateFormNote,
} from "./registrationLogic";
import type { UseRegistration } from "./useRegistration";

export type Registration = Pick<UseRegistration, "view" | "readFailed">;

export function RegistrationStatus({
  registration,
  now,
  size,
  sentenceShown = true,
}: Readonly<{
  registration: Registration;
  now: number;
  size?: "sm";
  /** False where another line stands in for the status sentence. */
  sentenceShown?: boolean;
}>) {
  const { view, readFailed } = registration;
  const described = view === null ? null : describeRegistration(view, now);
  const status = (
    <>
      {described !== null && sentenceShown && (
        <p>
          <StatusText kind={described.tone} size={size}>
            {described.sentence}
          </StatusText>
        </p>
      )}
      {view !== null && shouldShowLessPrivateFormNote(view) && (
        <div className="w-full">
          <RefusalNotice reason={LESS_PRIVATE_FORM_NOTE} />
        </div>
      )}
    </>
  );
  return (
    <AsyncRegion
      state={deriveAsyncRegionState(registrationRead(view, readFailed))}
      reading={null}
      outageNotice={<RefusalNotice reason={READ_IS_STALE} />}
      content={status}
      failed={
        <p>
          <StatusText kind="error" size={size}>
            {WEBHOOK_STATUS_NOT_READ}
          </StatusText>
        </p>
      }
    />
  );
}
