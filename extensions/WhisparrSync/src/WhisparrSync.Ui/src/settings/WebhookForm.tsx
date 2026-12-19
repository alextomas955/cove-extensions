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
import { Field, HELPER_CLASS, TextInput, VALUE_MONO_CLASS } from "@cove-extensions/ui-shared";

import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { DISCLOSURE_SUMMARY_CLASS } from "../common/ui/textRoles";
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
  WEBHOOK_SECRET_MASK,
} from "./settingsCopy";
import type { CopyResult, CopyTarget, UseRegistration } from "./useRegistration";
import { callbackAddressIsLocal, registerRefusal } from "./registrationLogic";

export function WebhookForm({
  registration,
  connectionReason,
  collapsed,
  whisparrBase,
}: Readonly<{
  registration: UseRegistration;
  /** Why nothing can be registered while the connection check fails, or null once it passed. */
  connectionReason: string | null;
  /** Folds the address and the by-hand details under a disclosure, leaving Register in view. */
  collapsed: boolean;
  /** Where a browser opens Whisparr, so the page the by-hand steps name is a link. */
  whisparrBase: string;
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

  let registerAnswer: string | null = null;
  if (registerFailed) registerAnswer = WEBHOOK_REGISTRATION_FAILED;
  else if (refusal !== null) registerAnswer = webhookRefusedSentence(refusal);

  // Directly above the control it warns about.
  const lockOutNote =
    view !== null && !view.registrationIsSafe ? (
      <RefusalNotice reason={REGISTRATION_WOULD_LOCK_COVE_DOWN} />
    ) : null;

  const registerControl = (
    <DisabledControl
      name={
        registering ? WEBHOOK_REGISTERING : collapsed ? WEBHOOK_REGISTER : WEBHOOK_REGISTER_AGAIN
      }
      variant={collapsed ? "primary" : "ghost"}
      reason={reason}
      busy={registering}
      showReason
      onClick={registration.register}
    />
  );

  const details = (
    <div className="space-y-4">
      <div className="space-y-1">
        <Field label={WEBHOOK_ADDRESS} helper={local ? undefined : WEBHOOK_ADDRESS_HELPER}>
          {(id, describedBy) => (
            <div className="flex flex-wrap items-center gap-3">
              <div className="min-w-0 flex-1">
                <TextInput
                  id={id}
                  describedBy={local ? localNoteId : describedBy}
                  value={address}
                  onChange={registration.editAddress}
                  mono
                />
              </div>
              <DisabledControl
                name={WEBHOOK_COPY}
                variant="ghost"
                reason={address.trim() === "" ? NOTHING_TO_REGISTER : null}
                showReason
                onClick={registration.copy}
              />
              <CopyOutcome result={registration.copyResult} target="url" />
            </div>
          )}
        </Field>
        {local ? (
          <div id={localNoteId}>
            <RefusalNotice reason={CALLBACK_ADDRESS_IS_LOCAL} />
          </div>
        ) : null}
      </div>
      {collapsed ? null : (
        <div className="space-y-2">
          {lockOutNote}
          <div className="flex flex-wrap items-center gap-3" aria-busy={registering}>
            {registerControl}
          </div>
        </div>
      )}
      {view === null ? null : (
        <div className="space-y-1">
          <p className={HELPER_CLASS}>
            <PlaceSentence sentence={WEBHOOK_BY_HAND} whisparrBase={whisparrBase} />
          </p>
          <div className="flex flex-wrap items-center gap-3">
            <span className={VALUE_MONO_CLASS}>{view.secretHeader}</span>
            <span className={VALUE_MONO_CLASS}>{WEBHOOK_SECRET_MASK}</span>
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
      {collapsed ? (
        <div className="space-y-2">
          {lockOutNote}
          <div className="flex flex-wrap items-center gap-3" aria-busy={registering}>
            {registerControl}
          </div>
        </div>
      ) : (
        details
      )}

      <OutcomeLine kind="error" sentence={registerAnswer} />

      {collapsed ? (
        <details
          open={opened || local || refusal !== null}
          onToggle={(event) => {
            setOpened(event.currentTarget.open);
          }}
        >
          <summary className={DISCLOSURE_SUMMARY_CLASS}>{WEBHOOK_MORE}</summary>
          <div className="mt-3">{details}</div>
        </details>
      ) : null}
    </div>
  );
}

function CopyOutcome({ result, target }: Readonly<{ result: CopyResult; target: CopyTarget }>) {
  let sentence: string | null = null;
  if (result.status !== "idle" && result.target === target) {
    if (result.status === "copied") sentence = WEBHOOK_ADDRESS_COPIED;
    else
      sentence =
        target === "url" ? WEBHOOK_CLIPBOARD_NOT_REACHED : WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED;
  }
  return (
    <OutcomeLine kind={result.status === "copied" ? "success" : "error"} sentence={sentence} />
  );
}
