/** The name Whisparr searches for instead of a studio's own. */
import { useEffect, useId, useLayoutEffect, useRef, useState, type SubmitEvent } from "react";
import { createPortal } from "react-dom";
import { EditModal } from "@cove/runtime/components";
import { BUTTON_CLASS, HELPER_CLASS, Spinner, useOverlayKeys } from "@cove-extensions/ui-shared";

import { describeRefusal } from "../common/lib/refusal";
import { CANCEL, CHANGE_DID_NOT_FINISH, PRESS_WAS_REFUSED } from "../common/ui/copy";
import { MarkedLine } from "../common/ui/MarkedLine";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import {
  SEARCH_NAME,
  SEARCH_NAME_EXPLANATION,
  SEARCH_NAME_FIELD,
  SEARCH_NAME_HELPER,
  SEARCH_NAME_NOT_REMOVED,
  SEARCH_NAME_NOT_SAVED,
  SEARCH_NAME_NOT_VALID,
  SEARCH_NAME_REMOVE,
  SEARCH_NAME_REMOVING,
  SEARCH_NAME_SAVE,
  SEARCH_NAME_SAVING,
} from "./monitoringCopy";
import { isMade, type MonitorPress } from "./monitorPress";
import type { Monitoring } from "./useMonitoring";

const REMOVED = "";

// As the server judges it: Whisparr compares names by their letters and digits alone.
const LETTER_OR_DIGIT = /[\p{L}\p{Nd}]/u;

// The server's own limit.
const LONGEST_NAME = 200;

/** Why the name was not changed, or null where the press has no answer yet. */
function problemOf(press: MonitorPress, asked: string): string | null {
  const noAnswer = asked === REMOVED ? SEARCH_NAME_NOT_REMOVED : SEARCH_NAME_NOT_SAVED;
  switch (press.kind) {
    case "atRest":
    case "inFlight":
      return null;
    case "refused":
      return press.by === "unreachable" ? noAnswer : PRESS_WAS_REFUSED[press.by];
    case "unanswered":
      return CHANGE_DID_NOT_FINISH;
    case "answered": {
      const { refusal } = press.answer;
      return refusal.kind === "didNotReachWhisparr"
        ? noAnswer
        : describeRefusal(refusal, { kind: "studio", source: null }, "action");
    }
  }
}

export function SearchNameDialog({
  monitoring: { view, press, changing },
  onSend,
  onMade,
  onLeave,
}: Readonly<{
  monitoring: Monitoring;
  /** Given a blank name to remove the one the studio has. */
  onSend: (name: string) => void;
  onMade: () => void;
  onLeave: () => void;
}>) {
  // As the dialog opened with it. A read that Whisparr does not answer has no name.
  const [held] = useState(view?.searchName ?? REMOVED);
  const [text, setText] = useState(held);
  const [notValid, setNotValid] = useState(false);
  const [asked, setAsked] = useState<string | null>(null);
  const dialog = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const inputId = useId();
  const helperId = useId();
  const errorId = useId();

  // Cove's modal closes on Escape and on a press outside. It does not keep Tab inside, and does not
  // return the focus.
  useOverlayKeys(dialog, {
    onClose: onLeave,
    nav: "dialog",
    enabled: false,
    closeOnOutsideClick: false,
  });
  useLayoutEffect(() => input.current?.focus(), []);

  // An earlier press can still be the last one while a new one is on its way.
  const isAnswerToThis =
    asked !== null &&
    press.kind !== "atRest" &&
    press.sent.verb === "search-name" &&
    press.sent.name === asked;
  const made = isAnswerToThis && isMade(press, view);
  const problem = isAnswerToThis && !changing && !made ? problemOf(press, asked) : null;
  const busy = asked !== null && problem === null;

  useEffect(() => {
    if (made) onMade();
  }, [made, onMade]);

  // The server refuses a control character, and a copied name can have a tab in it.
  const name = text.replace(/\p{Cc}/gu, " ").trim();

  const send = (changed: string) => {
    setNotValid(false);
    setAsked(changed);
    onSend(changed);
  };

  const save = (event: SubmitEvent) => {
    event.preventDefault();
    if (LETTER_OR_DIGIT.test(name)) {
      send(name);
      return;
    }
    setNotValid(true);
    input.current?.focus();
  };

  return createPortal(
    <div ref={dialog}>
      <EditModal title={SEARCH_NAME} open onClose={onLeave} maxWidthClassName="sm:max-w-md">
        <form className="space-y-4" onSubmit={save}>
          <p className="text-sm text-secondary">{SEARCH_NAME_EXPLANATION}</p>
          <div>
            <label htmlFor={inputId} className="mb-1 block text-xs text-secondary">
              {SEARCH_NAME_FIELD}
            </label>
            {/* Looks like the fields of Cove's own edit dialogs. Cove's `TextInput` takes no id. */}
            <input
              ref={input}
              id={inputId}
              type="text"
              value={text}
              maxLength={LONGEST_NAME}
              readOnly={busy}
              autoComplete="off"
              aria-invalid={notValid ? true : undefined}
              aria-describedby={notValid ? `${errorId} ${helperId}` : helperId}
              onChange={(event) => {
                setText(event.target.value);
                setNotValid(false);
                // A later read can still show the name asked for, which would close the dialog.
                setAsked(null);
              }}
              className="min-h-11 w-full rounded border border-border bg-card px-3 py-2 text-sm text-foreground focus:border-accent focus:outline-none sm:min-h-0"
            />
            {notValid && (
              <span id={errorId} className="mt-1 block">
                <MarkedLine mark="problem" sentence={SEARCH_NAME_NOT_VALID} />
              </span>
            )}
            <span
              id={helperId}
              className={`mt-1 block ${HELPER_CLASS}`}
              style={{ overflowWrap: "anywhere" }}
            >
              {SEARCH_NAME_HELPER}
            </span>
          </div>
          <OutcomeLine
            outcome={problem === null ? null : { mark: "problem", sentence: problem }}
            size="sm"
          />
          <div className="grid grid-cols-2 gap-3 sm:flex sm:flex-wrap sm:items-center sm:justify-end">
            {held !== REMOVED && (
              <div className="col-span-2 sm:flex-1">
                <button
                  type="button"
                  disabled={busy}
                  onClick={() => send(REMOVED)}
                  className={`flex w-full justify-center sm:w-auto ${BUTTON_CLASS.ghost}`}
                >
                  {busy && asked === REMOVED ? (
                    <>
                      <Spinner className="h-3.5 w-3.5 shrink-0" />
                      {SEARCH_NAME_REMOVING}
                    </>
                  ) : (
                    SEARCH_NAME_REMOVE
                  )}
                </button>
              </div>
            )}
            <button
              type="button"
              disabled={busy}
              onClick={onLeave}
              className="min-h-11 px-4 py-2 text-sm text-secondary disabled:cursor-not-allowed disabled:opacity-60 sm:min-h-0"
            >
              {CANCEL}
            </button>
            {/* Cove's `SaveButton` with a spinner, which that one does not draw. */}
            <button
              type="submit"
              disabled={busy || name === "" || name === held}
              className="flex min-h-11 items-center justify-center gap-2 rounded-lg border border-transparent bg-accent px-6 py-2 text-sm text-white transition-colors hover:bg-accent-hover disabled:opacity-50 sm:min-h-0"
            >
              {busy && asked !== REMOVED ? (
                <>
                  <Spinner className="h-4 w-4 shrink-0" />
                  {SEARCH_NAME_SAVING}
                </>
              ) : (
                SEARCH_NAME_SAVE
              )}
            </button>
          </div>
        </form>
      </EditModal>
    </div>,
    document.body,
  );
}
