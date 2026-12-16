/**
 * The import callback: the address to hand Whisparr, the two ways of handing it over, and the
 * registration status.
 *
 * Neither the address shown nor the one copied carries the secret. A webhook added by hand carries
 * it in a header, as a registration does. Register sends the whole edited address, and the server
 * honours only its scheme, host, port and path prefix.
 */
import { Field, SectionCard, Spinner, StatusText, TextInput } from "@cove-extensions/ui-shared";

import type { CallbackView } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { READ_IS_STALE } from "../common/ui/copy";
import {
  WEBHOOK_ADDRESS,
  WEBHOOK_ADDRESS_COPIED,
  WEBHOOK_ADDRESS_HELPER,
  WEBHOOK_BY_HAND,
  WEBHOOK_CLIPBOARD_NOT_REACHED,
  WEBHOOK_COPY,
  WEBHOOK_COPY_SECRET,
  WEBHOOK_DESCRIPTION,
  WEBHOOK_NOTHING_TO_COPY,
  WEBHOOK_READING_THE_STATUS,
  WEBHOOK_REGISTER,
  WEBHOOK_REGISTERING,
  WEBHOOK_STATUS_NOT_READ,
  WEBHOOK_TITLE,
  REGISTRATION_WOULD_LOCK_COVE_DOWN,
  CALLBACK_ADDRESS_IS_LOCAL,
  LESS_PRIVATE_FORM_NOTE,
  webhookRefusedSentence,
  webhookRegistrationFailedSentence,
} from "./settingsCopy";
import type { CopyResult } from "./useRegistration";
import {
  callbackAddressIsLocal,
  describeRegistration,
  registerRefusal,
  registrationRead,
  shouldShowLessPrivateFormNote,
} from "./registrationLogic";

export interface ImportWebhookSectionProps {
  view: CallbackView | null;
  readFailed: boolean;
  address: string;
  registering: boolean;
  registerError: string | null;
  copyResult: CopyResult;
  /** The instant the last import's age is measured from. */
  now: number;
  /** The one reason several controls on this page share, stated once by the page's own notice. */
  sharedReason: string | null;
  /** Why nothing can be registered while the connection check fails, or null once it passed. */
  connectionReason: string | null;
  onAddressChange: (next: string) => void;
  onCopy: () => void;
  onCopySecret: () => void;
  onRegister: () => void;
}

export function ImportWebhookSection({
  view,
  readFailed,
  address,
  registering,
  registerError,
  copyResult,
  now,
  sharedReason,
  connectionReason,
  onAddressChange,
  onCopy,
  onCopySecret,
  onRegister,
}: Readonly<ImportWebhookSectionProps>) {
  const registerReason = registerRefusal({
    connectionReason,
    sharedReason,
    registering,
    address,
  });

  return (
    <SectionCard title={WEBHOOK_TITLE} description={WEBHOOK_DESCRIPTION}>
      <div className="space-y-4">
        <Field label={WEBHOOK_ADDRESS} labelStyle="mono" helper={WEBHOOK_ADDRESS_HELPER}>
          {(id, describedBy) => (
            <TextInput
              id={id}
              describedBy={describedBy}
              value={address}
              onChange={onAddressChange}
              mono
            />
          )}
        </Field>

        {callbackAddressIsLocal(address) ? (
          <div role="note">
            <StatusText kind="warning">{CALLBACK_ADDRESS_IS_LOCAL}</StatusText>
          </div>
        ) : null}

        {view !== null && !view.registrationIsSafe ? (
          <div role="note">
            <StatusText kind="warning">{REGISTRATION_WOULD_LOCK_COVE_DOWN}</StatusText>
          </div>
        ) : null}

        {/* Handing the address to Whisparr is a different subject from setting it, so a hairline
            closes the address above rather than spacing alone. */}
        <div className="space-y-2 border-t border-border pt-4">
          <div className="flex flex-wrap items-center gap-3" aria-busy={registering}>
            <DisabledControl
              name={WEBHOOK_COPY}
              variant="ghost"
              reason={address.trim() === "" ? WEBHOOK_NOTHING_TO_COPY : null}
              onClick={onCopy}
            />
            <DisabledControl
              name={registering ? WEBHOOK_REGISTERING : WEBHOOK_REGISTER}
              reason={registerReason}
              onClick={onRegister}
            />
            {registering ? <Spinner /> : null}
            <CopyOutcome result={copyResult} />

            {/* The status sits at the row's right edge while it fits on the line, and wraps under
                the controls when it does not. */}
            <div className="ml-auto">
              <AsyncRegion
                state={deriveAsyncRegionState(registrationRead(view, readFailed))}
                reading={<StatusText kind="muted">{WEBHOOK_READING_THE_STATUS}</StatusText>}
                outageNotice={<StatusText kind="error">{READ_IS_STALE}</StatusText>}
                content={<Status view={view} now={now} />}
                empty={<Status view={view} now={now} />}
                failed={<StatusText kind="error">{WEBHOOK_STATUS_NOT_READ}</StatusText>}
              />
            </div>
          </div>

          {registerError === null ? null : (
            <StatusText kind="error">{webhookRegistrationFailedSentence(registerError)}</StatusText>
          )}

          {view === null ? null : (
            <div className="space-y-1">
              <StatusText kind="muted">{WEBHOOK_BY_HAND}</StatusText>
              <div className="flex flex-wrap items-center gap-3">
                <span className="font-mono text-sm text-primary">{view.secretHeader}</span>
                <span className="break-all font-mono text-sm text-primary">{view.secret}</span>
                <DisabledControl
                  name={WEBHOOK_COPY_SECRET}
                  variant="ghost"
                  reason={null}
                  onClick={onCopySecret}
                />
              </div>
            </div>
          )}
        </div>
      </div>
    </SectionCard>
  );
}

function Status({ view, now }: Readonly<{ view: CallbackView | null; now: number }>) {
  if (view === null) {
    return null;
  }

  const described = describeRegistration(view, now);

  return (
    <div className="space-y-1">
      <div>
        <StatusText kind={described.tone}>{described.sentence}</StatusText>
      </div>
      {view.refusal === null ? null : (
        <div>
          <StatusText kind="error">{webhookRefusedSentence(view.refusal)}</StatusText>
        </div>
      )}
      {shouldShowLessPrivateFormNote(view) ? (
        <div role="note">
          <StatusText kind="warning">{LESS_PRIVATE_FORM_NOTE}</StatusText>
        </div>
      ) : null}
    </div>
  );
}

function CopyOutcome({ result }: Readonly<{ result: CopyResult }>) {
  if (result.status === "copied") {
    return <StatusText kind="success">{WEBHOOK_ADDRESS_COPIED}</StatusText>;
  }
  if (result.status === "failed") {
    return <StatusText kind="error">{WEBHOOK_CLIPBOARD_NOT_REACHED}</StatusText>;
  }
  return null;
}
