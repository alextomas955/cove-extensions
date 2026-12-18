/**
 * The connection's own fields and what the last test of them answered, drawn by the first-run step
 * and by the connection controls.
 *
 * The API key travels in only. No prop can carry a stored key, so the pill reports presence and
 * never a value.
 */
import { Field, INPUT_CLASS, StatusPill, StatusText, TextInput } from "@cove-extensions/ui-shared";

import type { WhisparrSyncSettingsView } from "../wire";
import { StateGlyph } from "../common/ui/StateGlyph";
import {
  CONNECT_ADDRESS,
  CONNECT_ADDRESS_HELPER,
  CONNECT_ADDRESS_PLACEHOLDER,
  CONNECT_API_KEY,
  CONNECT_API_KEY_HELPER,
  CONNECT_API_KEY_WHERE,
  CONNECT_WEB_ADDRESS,
  CONNECT_WEB_ADDRESS_HELPER,
  CONNECT_WEB_ADDRESS_SUMMARY,
  connectedSentence,
  connectTestDidNotRunSentence,
  connectTestingSentence,
  KEY_IS_SET,
} from "./settingsCopy";
import { sentenceForKind, type TransientTest } from "./connectLogic";
import type { SettingsDraft } from "./settingsDraftLogic";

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
}: Readonly<ConnectionFieldsProps>) {
  const { keyIsSet } = settings.connection;

  return (
    <>
      <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
        <Field label={CONNECT_ADDRESS} labelStyle="mono" helper={CONNECT_ADDRESS_HELPER}>
          {(id, describedBy) => (
            <TextInput
              id={id}
              describedBy={describedBy}
              value={draft.address}
              onChange={onAddressChange}
              placeholder={CONNECT_ADDRESS_PLACEHOLDER}
            />
          )}
        </Field>

        <Field
          label={CONNECT_API_KEY}
          labelStyle="mono"
          helper={keyIsSet ? CONNECT_API_KEY_HELPER : CONNECT_API_KEY_WHERE}
        >
          {(id, describedBy) => (
            <KeyField
              id={id}
              describedBy={describedBy}
              value={draft.apiKey}
              keyIsSet={keyIsSet}
              onChange={onKeyChange}
            />
          )}
        </Field>
      </div>

      <details open={settings.webAddress !== ""}>
        <summary className="cursor-pointer text-sm text-accent">
          {CONNECT_WEB_ADDRESS_SUMMARY}
        </summary>
        <div className="mt-3">
          <Field label={CONNECT_WEB_ADDRESS} labelStyle="mono" helper={CONNECT_WEB_ADDRESS_HELPER}>
            {(id, describedBy) => (
              <TextInput
                id={id}
                describedBy={describedBy}
                value={draft.webAddress}
                onChange={onWebAddressChange}
              />
            )}
          </Field>
        </div>
      </details>
    </>
  );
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
  value,
  keyIsSet,
  onChange,
}: Readonly<{
  /** The id the enclosing `Field` owns, so the label names this input. */
  id: string;
  describedBy: string | undefined;
  value: string;
  keyIsSet: boolean;
  onChange: (next: string) => void;
}>) {
  return (
    <div className="relative">
      <input
        id={id}
        aria-describedby={describedBy}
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
          <StatusPill variant="green" icon={<StateGlyph iconKey="check" />}>
            {KEY_IS_SET}
          </StatusPill>
        </span>
      ) : null}
    </div>
  );
}

export function TestResult({ test }: Readonly<{ test: TransientTest }>) {
  if (test.phase === "none") {
    return null;
  }
  if (test.phase === "running") {
    return <StatusText kind="muted">{connectTestingSentence(test.address)}</StatusText>;
  }
  if (test.phase === "failed") {
    return <StatusText kind="error">{connectTestDidNotRunSentence(test.message)}</StatusText>;
  }

  const { result } = test;
  if (result.kind === "connected") {
    return <StatusText kind="success">{connectedSentence(result.version)}</StatusText>;
  }

  return <StatusText kind="error">{sentenceForKind(result.kind, result)}</StatusText>;
}
