/**
 * The address to hand Whisparr and the two ways of handing it over. The setup card draws this in
 * its webhook step, with the address and the by-hand details folded away, and the options card
 * draws it otherwise.
 *
 * Neither the address shown nor the one copied carries the secret. A webhook added by hand carries
 * it in a header, as a registration does. Register sends the whole edited address, and the server
 * honours only its scheme, host, port and path prefix.
 */
import { useId, useState } from "react";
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
  WEBHOOK_MORE,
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
  collapsed,
}: Readonly<{
  registration: UseRegistration;
  /** Why nothing can be registered while the connection check fails, or null once it passed. */
  connectionReason: string | null;
  /** Folds the address and the by-hand details under a disclosure, leaving Register in view. */
  collapsed: boolean;
}>) {
  const { view, address, registering, registerError } = registration;
  const refusal = view?.refusal ?? null;
  const local = callbackAddressIsLocal(address);
  // Opened by the reader or by a local address, and kept open once opened, so an edit that makes
  // the address no longer local does not fold the field away while it is being typed in.
  const [opened, setOpened] = useState(false);
  const localNoteId = useId();

  const details = (
    <div className="space-y-4">
      <div className="space-y-1">
        <Field
          label={WEBHOOK_ADDRESS}
          labelStyle="mono"
          helper={local ? undefined : WEBHOOK_ADDRESS_HELPER}
        >
          {(id, describedBy) => (
            <TextInput
              id={id}
              describedBy={local ? localNoteId : describedBy}
              value={address}
              onChange={registration.editAddress}
              mono
            />
          )}
        </Field>
        {local ? (
          <div role="note" id={localNoteId}>
            <StatusText kind="warning">{CALLBACK_ADDRESS_IS_LOCAL}</StatusText>
          </div>
        ) : null}
      </div>
      <div className="flex flex-wrap items-center gap-3">
        <DisabledControl
          name={WEBHOOK_COPY}
          variant="ghost"
          reason={address.trim() === "" ? WEBHOOK_NOTHING_TO_COPY : null}
          onClick={registration.copy}
        />
        <CopyOutcome result={registration.copyResult} />
      </div>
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

  return (
    <div className="space-y-3">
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
        {registering ? <Spinner /> : null}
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

      {collapsed ? (
        <details
          open={opened || local}
          onToggle={(event) => {
            setOpened(event.currentTarget.open);
          }}
        >
          <summary className="cursor-pointer text-sm text-accent">{WEBHOOK_MORE}</summary>
          <div className="mt-3">{details}</div>
        </details>
      ) : (
        details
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
