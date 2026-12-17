/**
 * The address to hand Whisparr and the two ways of handing it over. The status card draws this
 * under the webhook check while that check asks for a registration, and the imports card draws it
 * otherwise.
 *
 * Neither the address shown nor the one copied carries the secret. A webhook added by hand carries
 * it in a header, as a registration does. Register sends the whole edited address, and the server
 * honours only its scheme, host, port and path prefix.
 */
import { Field, Spinner, StatusText, TextInput } from "@cove-extensions/ui-shared";

import { DisabledControl } from "../common/ui/DisabledControl";
import {
  CALLBACK_ADDRESS_IS_LOCAL,
  REGISTRATION_WOULD_LOCK_COVE_DOWN,
  WEBHOOK_ADDRESS,
  WEBHOOK_ADDRESS_COPIED,
  WEBHOOK_ADDRESS_HELPER,
  WEBHOOK_BY_HAND,
  WEBHOOK_CLIPBOARD_NOT_REACHED,
  WEBHOOK_COPY,
  WEBHOOK_COPY_SECRET,
  WEBHOOK_NOTHING_TO_COPY,
  WEBHOOK_REGISTER,
  WEBHOOK_REGISTERING,
  webhookRefusedSentence,
  webhookRegistrationFailedSentence,
} from "./settingsCopy";
import type { CopyResult, UseRegistration } from "./useRegistration";
import { callbackAddressIsLocal, registerRefusal } from "./registrationLogic";

export function WebhookForm({
  registration,
  connectionReason,
}: Readonly<{
  registration: UseRegistration;
  /** Why nothing can be registered while the connection check fails, or null once it passed. */
  connectionReason: string | null;
}>) {
  const { view, address, registering, registerError } = registration;
  const refusal = view?.refusal ?? null;

  return (
    <div className="space-y-4">
      <Field label={WEBHOOK_ADDRESS} labelStyle="mono" helper={WEBHOOK_ADDRESS_HELPER}>
        {(id, describedBy) => (
          <TextInput
            id={id}
            describedBy={describedBy}
            value={address}
            onChange={registration.editAddress}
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

      <div className="flex flex-wrap items-center gap-3" aria-busy={registering}>
        <DisabledControl
          name={registering ? WEBHOOK_REGISTERING : WEBHOOK_REGISTER}
          reason={registerRefusal({ connectionReason, registering, address })}
          onClick={registration.register}
        />
        <DisabledControl
          name={WEBHOOK_COPY}
          variant="ghost"
          reason={address.trim() === "" ? WEBHOOK_NOTHING_TO_COPY : null}
          onClick={registration.copy}
        />
        {registering ? <Spinner /> : null}
        <CopyOutcome result={registration.copyResult} />
      </div>

      {registerError === null ? null : (
        <div>
          <StatusText kind="error">{webhookRegistrationFailedSentence(registerError)}</StatusText>
        </div>
      )}
      {refusal === null ? null : (
        <div>
          <StatusText kind="error">{webhookRefusedSentence(refusal)}</StatusText>
        </div>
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
              onClick={registration.copySecret}
            />
          </div>
        </div>
      )}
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
