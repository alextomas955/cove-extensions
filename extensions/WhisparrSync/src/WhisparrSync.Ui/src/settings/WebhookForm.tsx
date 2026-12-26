/**
 * The import webhook's controls. The setup card draws them in its webhook step: one control that
 * lets Cove find an address Whisparr reaches it at, and, once Whisparr reached none, the addresses
 * it tried, a field for an address the reader knows and the steps to add the webhook by hand. The
 * connection card draws the field and the steps at all times.
 *
 * Neither the URL shown nor the one copied carries the secret. A webhook added by hand carries it
 * in a header, as a registration does.
 */
import { useState } from "react";
import {
  Field,
  HELPER_CLASS,
  StatusText,
  TextInput,
  VALUE_MONO_CLASS,
} from "@cove-extensions/ui-shared";

import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { Disclosure } from "./Disclosure";
import {
  NOTHING_TO_COPY,
  REGISTRATION_WOULD_LOCK_COVE_DOWN,
  unreachedLine,
  WEBHOOK_ADDRESS,
  WEBHOOK_ADDRESS_COPIED,
  WEBHOOK_ADDRESS_HELPER,
  WEBHOOK_ADDRESS_PLACEHOLDER,
  WEBHOOK_BY_HAND,
  WEBHOOK_BY_HAND_TITLE,
  WEBHOOK_CLIPBOARD_NOT_REACHED,
  WEBHOOK_CONNECT,
  WEBHOOK_CONNECTING,
  WEBHOOK_COPY,
  WEBHOOK_COPY_SECRET,
  WEBHOOK_REGISTRATION_FAILED,
  WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED,
  WEBHOOK_SECRET_MASK,
  WEBHOOK_STEP_BODY,
  WEBHOOK_TRY,
  WEBHOOK_TRYING,
  WEBHOOK_UNREACHED,
  WEBHOOK_URL,
  webhookReachedSentence,
  webhookRefusedSentence,
} from "./settingsCopy";
import type { CopyResult, CopyTarget, UseRegistration } from "./useRegistration";
import { registerRefusal } from "./registrationLogic";

export function WebhookForm({
  registration,
  connectionReason,
  mode,
  whisparrBase,
}: Readonly<{
  registration: UseRegistration;
  /** Why nothing can be registered while the connection check fails, or null once it passed. */
  connectionReason: string | null;
  /** The setup card's webhook step, or the connection card's Import webhook row. */
  mode: "setup" | "connection";
  /** Where a browser opens Whisparr, so the page the by-hand steps name is a link. */
  whisparrBase: string;
}>) {
  const { view, registering, connecting, registerFailed, refusal, unreached, reached } =
    registration;
  // The field and the by-hand steps join the setup step once an attempt did not register, and stay
  // while the next one runs.
  const [offered, setOffered] = useState(false);
  const failed = unreached.length > 0 || refusal !== null;
  if (failed && !offered) setOffered(true);
  const withAddress = mode === "connection" || failed || offered;
  const address = registration.address ?? (mode === "connection" ? (view?.coveAddress ?? "") : "");

  let registerAnswer: string | null = null;
  if (registerFailed) registerAnswer = WEBHOOK_REGISTRATION_FAILED;
  else if (refusal !== null) registerAnswer = webhookRefusedSentence(refusal);
  else if (reached !== null) registerAnswer = webhookReachedSentence(reached);

  // Directly above the control it warns about.
  const lockOutNote =
    view !== null && !view.registrationIsSafe ? (
      <RefusalNotice reason={REGISTRATION_WOULD_LOCK_COVE_DOWN} coveLinks />
    ) : null;

  return (
    <div className="space-y-3">
      {mode === "setup" && <p className={HELPER_CLASS}>{WEBHOOK_STEP_BODY}</p>}
      {lockOutNote}
      {mode === "setup" && !withAddress && (
        <div className="space-y-2">
          <div className="flex flex-wrap items-center gap-3" aria-busy={connecting}>
            <DisabledControl
              name={connecting ? WEBHOOK_CONNECTING : WEBHOOK_CONNECT}
              reason={registerRefusal({ connectionReason, registering, address: null })}
              busy={connecting}
              showReason
              onClick={registration.connect}
            />
          </div>
          <OutcomeLine kind="muted" sentence={connecting ? WEBHOOK_TRYING : null} coveLinks />
        </div>
      )}

      <OutcomeLine
        kind={reached === null ? "error" : "success"}
        sentence={registerAnswer}
        coveLinks
      />

      {unreached.length !== 0 && (
        <div role="alert" className="space-y-1">
          <StatusText kind="error">{WEBHOOK_UNREACHED}</StatusText>
          <ul className="list-none space-y-1">
            {unreached.map((line) => (
              <li key={line.address} className={`break-all ${VALUE_MONO_CLASS}`}>
                {unreachedLine(line.address, line.reason)}
              </li>
            ))}
          </ul>
        </div>
      )}

      {withAddress && (
        <>
          <Field label={WEBHOOK_ADDRESS} helper={WEBHOOK_ADDRESS_HELPER}>
            {(id, describedBy) => (
              <div className="flex flex-wrap items-center gap-3">
                <div className="min-w-0 flex-1">
                  <TextInput
                    id={id}
                    describedBy={describedBy}
                    value={address}
                    placeholder={WEBHOOK_ADDRESS_PLACEHOLDER}
                    onChange={registration.editAddress}
                    mono
                  />
                </div>
                <div className="flex flex-wrap items-center gap-3" aria-busy={registering}>
                  <DisabledControl
                    name={WEBHOOK_TRY}
                    variant={mode === "setup" ? "primary" : "ghost"}
                    reason={registerRefusal({ connectionReason, registering, address })}
                    busy={registering && !connecting}
                    showReason
                    onClick={() => {
                      registration.tryAddress(address);
                    }}
                  />
                </div>
              </div>
            )}
          </Field>
          <Disclosure summary={WEBHOOK_BY_HAND_TITLE}>
            <ByHand registration={registration} whisparrBase={whisparrBase} />
          </Disclosure>
        </>
      )}
    </div>
  );
}

function ByHand({
  registration,
  whisparrBase,
}: Readonly<{ registration: UseRegistration; whisparrBase: string }>) {
  const { view, url, copyResult } = registration;
  // Without a clipboard the reader copies the value from the page, so it has to be on the page.
  const secretShown = copyResult.status === "failed" && copyResult.target === "secret";
  return (
    <div className="space-y-4">
      <p className={HELPER_CLASS}>
        <PlaceSentence sentence={WEBHOOK_BY_HAND} whisparrBase={whisparrBase} coveLinks />
      </p>
      <Field label={WEBHOOK_URL}>
        {(id, describedBy) => (
          <div className="flex flex-wrap items-center gap-3">
            <div className="min-w-0 flex-1">
              <TextInput
                id={id}
                describedBy={describedBy}
                value={url}
                onChange={registration.editUrl}
                mono
              />
            </div>
            <DisabledControl
              name={WEBHOOK_COPY}
              variant="ghost"
              reason={url.trim() === "" ? NOTHING_TO_COPY : null}
              showReason
              onClick={registration.copy}
            />
            <CopyOutcome result={copyResult} target="url" />
          </div>
        )}
      </Field>
      {view !== null && (
        <div className="flex flex-wrap items-center gap-3">
          <span className={VALUE_MONO_CLASS}>{view.secretHeader}</span>
          <span className={`break-all ${VALUE_MONO_CLASS}`}>
            {secretShown ? view.secret : WEBHOOK_SECRET_MASK}
          </span>
          <DisabledControl
            name={WEBHOOK_COPY_SECRET}
            variant="ghost"
            reason={null}
            onClick={registration.copySecret}
          />
          <CopyOutcome result={copyResult} target="secret" />
        </div>
      )}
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
    <OutcomeLine
      kind={result.status === "copied" ? "success" : "error"}
      sentence={sentence}
      coveLinks
    />
  );
}
