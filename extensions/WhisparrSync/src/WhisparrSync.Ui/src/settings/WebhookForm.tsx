/**
 * The address to hand Whisparr and the two ways of handing it over. The setup card draws this in
 * its webhook step, with the address and the by-hand details folded away under a primary Register.
 * The options card draws it once the webhook is registered, with the address first and registering
 * again offered as a secondary control after it.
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
  NOTHING_TO_REGISTER,
  REGISTRATION_WOULD_LOCK_COVE_DOWN,
  WEBHOOK_ADDRESS,
  WEBHOOK_ADDRESS_COPIED,
  WEBHOOK_ADDRESS_HELPER,
  WEBHOOK_BY_HAND,
  WEBHOOK_CLIPBOARD_NOT_REACHED,
  WEBHOOK_COPY,
  WEBHOOK_COPY_SECRET,
  WEBHOOK_MORE,
  WEBHOOK_REGISTER,
  WEBHOOK_REGISTER_AGAIN,
  WEBHOOK_REGISTERING,
  webhookRefusedSentence,
  WEBHOOK_REGISTRATION_FAILED,
  WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED,
} from "./settingsCopy";
import type { CopyResult, CopyTarget, UseRegistration } from "./useRegistration";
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
  const { view, address, registering, registerFailed } = registration;
  const refusal = view?.refusal ?? null;
  const local = callbackAddressIsLocal(address);
  // Opened by the reader, by a local address or by Whisparr's refusal, which is fixed in the
  // address. Kept open once opened, so an edit that makes the address no longer local does not fold
  // the field away while it is being typed in.
  const [opened, setOpened] = useState(false);
  const localNoteId = useId();
  const reason = registerRefusal({ connectionReason, registering, address });

  // A disabled button cannot take focus, so its off-screen reason never reaches a keyboard reader.
  // The visible copy is hidden from the accessibility tree, where the control's name carries it.
  // While the registration runs, the control's name and the spinner already say so.
  const registerControl = (
    <>
      <DisabledControl
        name={
          registering ? WEBHOOK_REGISTERING : collapsed ? WEBHOOK_REGISTER : WEBHOOK_REGISTER_AGAIN
        }
        variant={collapsed ? "primary" : "ghost"}
        reason={reason}
        onClick={registration.register}
      />
      {registering ? <Spinner /> : null}
      {reason === null || registering ? null : (
        <span aria-hidden="true">
          <StatusText kind="muted">{reason}</StatusText>
        </span>
      )}
    </>
  );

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
      <div
        className="flex flex-wrap items-center gap-3"
        aria-busy={collapsed ? undefined : registering}
      >
        <DisabledControl
          name={WEBHOOK_COPY}
          variant="ghost"
          reason={address.trim() === "" ? NOTHING_TO_REGISTER : null}
          onClick={registration.copy}
        />
        <CopyOutcome result={registration.copyResult} target="url" />
        {collapsed ? null : registerControl}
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
            <CopyOutcome result={registration.copyResult} target="secret" />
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

      {collapsed ? (
        <div className="flex flex-wrap items-center gap-3" aria-busy={registering}>
          {registerControl}
        </div>
      ) : (
        details
      )}

      {registerFailed ? (
        <div>
          <StatusText kind="error">{WEBHOOK_REGISTRATION_FAILED}</StatusText>
        </div>
      ) : null}
      {refusal === null ? null : (
        <div>
          <StatusText kind="error">{webhookRefusedSentence(refusal)}</StatusText>
        </div>
      )}

      {collapsed ? (
        <details
          open={opened || local || refusal !== null}
          onToggle={(event) => {
            setOpened(event.currentTarget.open);
          }}
        >
          <summary className="cursor-pointer text-sm text-accent">{WEBHOOK_MORE}</summary>
          <div className="mt-3">{details}</div>
        </details>
      ) : null}
    </div>
  );
}

function CopyOutcome({ result, target }: Readonly<{ result: CopyResult; target: CopyTarget }>) {
  if (result.status === "idle" || result.target !== target) return null;
  if (result.status === "copied") {
    return <StatusText kind="success">{WEBHOOK_ADDRESS_COPIED}</StatusText>;
  }
  return (
    <StatusText kind="error">
      {target === "url" ? WEBHOOK_CLIPBOARD_NOT_REACHED : WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED}
    </StatusText>
  );
}
