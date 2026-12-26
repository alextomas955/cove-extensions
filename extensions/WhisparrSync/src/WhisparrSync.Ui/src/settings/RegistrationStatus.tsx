/** The status of the import webhook, as the setup card states it. */
import { StatusText } from "@cove-extensions/ui-shared";

import { AsyncRegion } from "../common/ui/AsyncRegion";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { READ_IS_STALE } from "../common/ui/copy";
import { LESS_PRIVATE_FORM_NOTE, WEBHOOK_STATUS_NOT_READ } from "./settingsCopy";
import {
  describeRegistration,
  registrationRead,
  shouldShowLessPrivateFormNote,
} from "./registrationLogic";
import type { UseRegistration } from "./useRegistration";

export type Registration = Pick<UseRegistration, "view" | "readFailed">;

/**
 * The import webhook's status as last read, with the note about where the secret travels when it
 * applies. Nothing while the read runs.
 */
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
          <RefusalNotice reason={LESS_PRIVATE_FORM_NOTE} coveLinks />
        </div>
      )}
    </>
  );
  return (
    <AsyncRegion
      state={deriveAsyncRegionState(registrationRead(view, readFailed))}
      reading={null}
      outageNotice={<RefusalNotice reason={READ_IS_STALE} coveLinks />}
      content={status}
      empty={status}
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
