/**
 * The connection's own fields and what the last test of them answered, drawn by the first-run step
 * and by the connection controls.
 *
 * The API key travels in only. No prop can carry a stored key, so the pill reports presence and
 * never a value.
 */
import { useId, useState } from "react";
import { Field, INPUT_CLASS, StatusPill, StatusText, TextInput } from "@cove-extensions/ui-shared";

import type { WhisparrSyncSettingsView } from "../wire";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { StateGlyph } from "../common/ui/StateGlyph";
import { Disclosure } from "./Disclosure";
import {
  CONNECT_ADDRESS,
  CONNECT_ADDRESS_HELPER,
  CONNECT_API_KEY,
  CONNECT_API_KEY_FOR_NEW_ADDRESS,
  CONNECT_API_KEY_HELPER,
  CONNECT_API_KEY_REENTER,
  CONNECT_API_KEY_WHERE,
  CONNECT_CLEAR_STORED_KEY,
  CONNECT_KEEP_STORED_KEY,
  CONNECT_STORED_ADDRESS_HELPER,
  CONNECT_WEB_ADDRESS,
  CONNECT_WEB_ADDRESS_HELPER,
  CONNECT_WEB_ADDRESS_SUMMARY,
  KEY_IS_SET,
  KEY_WILL_BE_REMOVED_ON_SAVE,
} from "./settingsCopy";
import { invalidFieldOf, isAddressEdit, testOutcome, type TransientTest } from "./connectLogic";
import { isFirstRun, type SettingsDraft } from "./settingsDraftLogic";
import { isBareName, webAddressRefusal } from "./setupStatusLogic";

export interface ConnectionFieldsProps {
  settings: WhisparrSyncSettingsView;
  draft: SettingsDraft;
  onAddressChange: (next: string) => void;
  onKeyChange: (next: string) => void;
  onWebAddressChange: (next: string) => void;
}

export function ConnectionFields({
  settings,
  draft,
  onAddressChange,
  onKeyChange,
  onWebAddressChange,
  test,
  resultId,
  onClearStoredKey,
}: Readonly<
  ConnectionFieldsProps & {
    /** The last test, whose answer marks the field it blames. */
    test: TransientTest;
    /** The id of the test answer, which describes the field it blames. */
    resultId: string;
    /** Offers to drop the stored key at the next save. */
    onClearStoredKey?: (cleared: boolean) => void;
  }
>) {
  const { keyIsSet } = settings.connection;
  const invalid = invalidFieldOf(test);
  const webAddressErrorId = useId();
  const removalId = useId();
  // Read as the field is left, so the disclosure does not open and close while a name is typed.
  const [leftAddress, setLeftAddress] = useState(draft.address);
  const webAddressError = webAddressRefusal(draft.webAddress);
  // The server keeps a stored key only for the address it was entered for.
  const keyIsKept = keyIsSet && !isAddressEdit(settings.connection.address, draft.address);
  let keyHelper: string | undefined = CONNECT_API_KEY_WHERE;
  // The notice of the removal stands in the place of the help, which would contradict it.
  if (draft.keyCleared) keyHelper = undefined;
  else if (invalid === "key") keyHelper = CONNECT_API_KEY_REENTER;
  else if (keyIsSet)
    keyHelper = keyIsKept ? CONNECT_API_KEY_HELPER : CONNECT_API_KEY_FOR_NEW_ADDRESS;

  return (
    <>
      <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
        <div
          onBlur={() => {
            setLeftAddress(draft.address);
          }}
        >
          <Field
            label={CONNECT_ADDRESS}
            helper={isFirstRun(settings) ? CONNECT_ADDRESS_HELPER : CONNECT_STORED_ADDRESS_HELPER}
          >
            {(id, helperId) => (
              <TextInput
                id={id}
                describedBy={idList(helperId, invalid === "address" ? resultId : undefined)}
                invalid={invalid === "address" ? true : undefined}
                value={draft.address}
                onChange={onAddressChange}
              />
            )}
          </Field>
        </div>

        <div>
          <Field label={CONNECT_API_KEY} helper={keyHelper}>
            {(id, helperId) => (
              <KeyField
                id={id}
                describedBy={idList(
                  helperId,
                  draft.keyCleared ? removalId : undefined,
                  invalid === "key" ? resultId : undefined,
                )}
                invalid={invalid === "key"}
                value={draft.apiKey}
                // A refused key is not one to keep, so the stored-key pill is not drawn beside it.
                keyIsSet={keyIsKept && invalid !== "key" && !draft.keyCleared}
                onChange={onKeyChange}
              />
            )}
          </Field>
          {onClearStoredKey === undefined ? null : (
            <div className="mt-1 space-y-1">
              {/* What the next save would do to the key, which is not what is stored. */}
              {draft.keyCleared ? (
                <div id={removalId}>
                  <RefusalNotice reason={KEY_WILL_BE_REMOVED_ON_SAVE} coveLinks />
                </div>
              ) : null}
              <button
                type="button"
                className="text-xs text-accent hover:underline"
                onClick={() => {
                  onClearStoredKey(!draft.keyCleared);
                }}
              >
                {draft.keyCleared ? CONNECT_KEEP_STORED_KEY : CONNECT_CLEAR_STORED_KEY}
              </button>
            </div>
          )}
        </div>
      </div>

      <Disclosure
        summary={CONNECT_WEB_ADDRESS_SUMMARY}
        defaultOpen={settings.webAddress !== "" || isBareName(leftAddress)}
      >
        <Field label={CONNECT_WEB_ADDRESS} helper={CONNECT_WEB_ADDRESS_HELPER}>
          {(id, helperId) => (
            <TextInput
              id={id}
              describedBy={idList(
                helperId,
                webAddressError === null ? undefined : webAddressErrorId,
              )}
              invalid={webAddressError === null ? undefined : true}
              value={draft.webAddress}
              onChange={onWebAddressChange}
            />
          )}
        </Field>
        {webAddressError === null ? null : (
          <p id={webAddressErrorId} className="mt-1">
            <StatusText kind="error">{webAddressError}</StatusText>
          </p>
        )}
      </Disclosure>
    </>
  );
}

// The ids that describe a field, as `aria-describedby` takes them, or undefined where there are none.
function idList(...ids: readonly (string | undefined)[]): string | undefined {
  const present = ids.filter((id) => id !== undefined);
  return present.length === 0 ? undefined : present.join(" ");
}

/**
 * The width the key pill draws at, measured against the host's own stylesheet, and the offset it is
 * inset by. The host's `pr-*` scale stops short of their sum, so the field's right padding is an
 * inline value and lives here with the pill it has to clear.
 */
const KEY_PILL_WIDTH_PX = 118;
const KEY_PILL_OFFSET_PX = 8;
const KEY_FIELD_PADDING_RIGHT_PX = KEY_PILL_WIDTH_PX + KEY_PILL_OFFSET_PX + 8;

function KeyField({
  id,
  describedBy,
  invalid,
  value,
  keyIsSet,
  onChange,
}: Readonly<{
  /** The id the enclosing `Field` owns, so the label names this input. */
  id: string;
  describedBy: string | undefined;
  invalid: boolean;
  value: string;
  keyIsSet: boolean;
  onChange: (next: string) => void;
}>) {
  return (
    <div className="relative">
      <input
        id={id}
        aria-describedby={describedBy}
        aria-invalid={invalid ? true : undefined}
        type="password"
        value={value}
        onChange={(e) => {
          onChange(e.target.value);
        }}
        className={INPUT_CLASS}
        style={keyIsSet ? { paddingRight: `${KEY_FIELD_PADDING_RIGHT_PX}px` } : undefined}
        // Browsers ignore `off` on a password field and fill it with a credential saved for this
        // origin, which here is the password the user signs in to Cove with. A filled field reads
        // as a typed key, so the page offers to save it and a press would store it as the Whisparr
        // key. `new-password` is the value that suppresses that fill.
        autoComplete="new-password"
      />
      {keyIsSet ? (
        // `-translate-y-1/2` sets `translate`, not `transform`. The pill takes no pointer events, so
        // a press over it reaches the field beneath.
        <span className="pointer-events-none absolute top-1/2 right-2 -translate-y-1/2">
          <StatusPill variant="gray" icon={<StateGlyph iconKey="check" />}>
            {KEY_IS_SET}
          </StatusPill>
        </span>
      ) : null}
    </div>
  );
}

/**
 * What the last test answered. The region is always mounted, so an answer is announced.
 *
 * @param failure a failure after the test, such as a save, which replaces its answer
 */
export function TestResult({
  test,
  id,
  failure = null,
}: Readonly<{ test: TransientTest; id: string; failure?: string | null }>) {
  const outcome =
    failure === null ? testOutcome(test) : { kind: "error" as const, sentence: failure };
  return (
    <div id={id}>
      <OutcomeLine kind={outcome.kind} sentence={outcome.sentence} coveLinks />
    </div>
  );
}
