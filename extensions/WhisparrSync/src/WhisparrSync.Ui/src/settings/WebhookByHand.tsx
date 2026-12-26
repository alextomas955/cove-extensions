/**
 * The steps to add the import webhook by hand: its URL and its secret, each with a control that
 * copies it.
 *
 * Neither the URL shown nor the one copied carries the secret. A webhook added by hand carries it
 * in a header, as a registration does.
 */
import { useState } from "react";
import { Field, HELPER_CLASS, TextInput, VALUE_MONO_CLASS } from "@cove-extensions/ui-shared";

import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import {
  NOTHING_TO_COPY,
  WEBHOOK_ADDRESS_COPIED,
  WEBHOOK_BY_HAND,
  WEBHOOK_CLIPBOARD_NOT_REACHED,
  WEBHOOK_COPY,
  WEBHOOK_COPY_SECRET,
  WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED,
  WEBHOOK_SECRET_MASK,
  WEBHOOK_URL,
} from "./settingsCopy";
import type { UseRegistration } from "./useRegistration";

/** What the last copy put on the clipboard, the webhook URL or the secret, and whether it did. */
interface CopyResult {
  readonly target: "url" | "secret";
  readonly copied: boolean;
}

export function ByHand({
  registration,
  whisparrBase,
}: Readonly<{ registration: UseRegistration; whisparrBase: string }>) {
  const { view, typedUrl, editUrl } = registration;
  const url = typedUrl ?? view?.registeredAddress ?? "";
  const [copyResult, setCopyResult] = useState<CopyResult | null>(null);
  // Without a clipboard the reader copies the value from the page, so it has to be on the page.
  const secretShown = copyResult?.target === "secret" && !copyResult.copied;

  const copy = (target: CopyResult["target"], text: string) => {
    const ended = (copied: boolean) => () => {
      setCopyResult({ target, copied });
    };
    // The DOM types declare the clipboard as always present, but a Cove reached over plain http is
    // not a secure context, and there the browser does not expose the property at all.
    if ("clipboard" in navigator)
      navigator.clipboard.writeText(text).then(ended(true), ended(false));
    else ended(false)();
  };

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
                onChange={(next) => {
                  editUrl(next);
                  // The outcome is about the URL that was copied.
                  setCopyResult(null);
                }}
                mono
              />
            </div>
            <DisabledControl
              name={WEBHOOK_COPY}
              variant="ghost"
              reason={url.trim() === "" ? NOTHING_TO_COPY : null}
              showReason
              onClick={() => {
                copy("url", url);
              }}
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
            onClick={() => {
              copy("secret", view.secret);
            }}
          />
          <CopyOutcome result={copyResult} target="secret" />
        </div>
      )}
    </div>
  );
}

function CopyOutcome({
  result,
  target,
}: Readonly<{ result: CopyResult | null; target: CopyResult["target"] }>) {
  let sentence: string | null = null;
  if (result?.target === target) {
    if (result.copied) sentence = WEBHOOK_ADDRESS_COPIED;
    else
      sentence =
        target === "url" ? WEBHOOK_CLIPBOARD_NOT_REACHED : WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED;
  }
  return (
    <OutcomeLine
      kind={result?.copied === true ? "success" : "error"}
      sentence={sentence}
      coveLinks
    />
  );
}
