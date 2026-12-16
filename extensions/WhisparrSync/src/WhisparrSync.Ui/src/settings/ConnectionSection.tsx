/**
 * The connection form: an address, a key, the address a browser opens Whisparr at, and the recorded
 * lines from the instance's own answers.
 *
 * The API key travels in only. No prop can carry a stored key, so the pill reports presence and
 * never a value.
 */
import {
  Field,
  INPUT_CLASS,
  SectionCard,
  Spinner,
  StatusPill,
  StatusText,
  TextInput,
} from "@cove-extensions/ui-shared";

import type { WhisparrSyncConnectionSettingsView, WhisparrSyncSettingsView } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { StateGlyph } from "../common/ui/StateGlyph";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { READ_IS_STALE } from "../common/ui/copy";
import {
  CONNECT_ADDRESS,
  CONNECT_ADDRESS_HELPER,
  CONNECT_ADDRESS_PLACEHOLDER,
  CONNECT_API_KEY,
  CONNECT_API_KEY_HELPER,
  CONNECT_CLEAR_STORED_KEY,
  CONNECT_DESCRIPTION,
  CONNECT_KEEP_STORED_KEY,
  CONNECT_READING_THE_STORED_CONNECTION,
  CONNECT_STORED_CONNECTION_NOT_READ,
  CONNECT_TEST,
  CONNECT_TESTING,
  CONNECT_TITLE,
  CONNECT_WEB_ADDRESS,
  CONNECT_WEB_ADDRESS_HELPER,
  connectedSentence,
  connectTestDidNotRunSentence,
  connectTestingSentence,
  KEY_IS_SET,
  KEY_NOT_STORED,
  KEY_WILL_BE_REMOVED_ON_SAVE,
  NEW_KEY_WILL_BE_SAVED,
} from "./settingsCopy";
import {
  describeRecorded,
  recordedRead,
  sentenceForKind,
  testUnavailability,
  type TransientTest,
} from "./connectLogic";
import type { SettingsDraft } from "./settingsDraftLogic";

export interface ConnectionSectionProps {
  settings: WhisparrSyncSettingsView | null;
  readFailed: boolean;
  draft: SettingsDraft;
  test: TransientTest;
  /** Whether Test asks about the stored connection rather than about the pair in the form. */
  testsStored: boolean;
  /** The one reason several controls on this page share, stated once by the page's own notice. */
  sharedReason: string | null;
  /** The instant the relative times are measured against. */
  now: number;
  onAddressChange: (next: string) => void;
  onKeyChange: (next: string) => void;
  onClearStoredKey: (cleared: boolean) => void;
  onWebAddressChange: (next: string) => void;
  onTest: () => void;
}

export function ConnectionSection({
  settings,
  readFailed,
  draft,
  test,
  testsStored,
  sharedReason,
  now,
  onAddressChange,
  onKeyChange,
  onClearStoredKey,
  onWebAddressChange,
  onTest,
}: Readonly<ConnectionSectionProps>) {
  const testing = test.phase === "running";
  const stored = settings === null ? null : settings.connection;

  const testReason = testUnavailability({
    shared: sharedReason,
    running: testing,
    address: draft.address ?? "",
    apiKey: draft.apiKey,
    testsStored,
  });

  return (
    <SectionCard title={CONNECT_TITLE} description={CONNECT_DESCRIPTION}>
      <div className="space-y-4">
        <AsyncRegion
          state={deriveAsyncRegionState(recordedRead(stored, readFailed))}
          reading={<StatusText kind="muted">{CONNECT_READING_THE_STORED_CONNECTION}</StatusText>}
          content={<RecordedLines stored={stored} now={now} />}
          empty={<RecordedLines stored={stored} now={now} />}
          outageNotice={<StatusText kind="error">{READ_IS_STALE}</StatusText>}
          failed={<StatusText kind="error">{CONNECT_STORED_CONNECTION_NOT_READ}</StatusText>}
        />

        <Field label={CONNECT_ADDRESS} labelStyle="mono" helper={CONNECT_ADDRESS_HELPER}>
          {(id, describedBy) => (
            <TextInput
              id={id}
              describedBy={describedBy}
              value={draft.address ?? ""}
              onChange={onAddressChange}
              placeholder={CONNECT_ADDRESS_PLACEHOLDER}
            />
          )}
        </Field>

        <Field label={CONNECT_API_KEY} labelStyle="mono" helper={CONNECT_API_KEY_HELPER}>
          {(id, describedBy) => (
            <KeyStateField
              id={id}
              describedBy={describedBy}
              value={draft.apiKey}
              storedKeyIsSet={stored === null ? null : stored.keyIsSet}
              onChange={onKeyChange}
            />
          )}
        </Field>

        <div className="flex items-center gap-3">
          <KeyIntent draft={draft} />
          {stored?.keyIsSet === true && !draft.keyCleared ? (
            <DisabledControl
              name={CONNECT_CLEAR_STORED_KEY}
              variant="ghost"
              reason={sharedReason}
              onClick={() => {
                onClearStoredKey(true);
              }}
            />
          ) : null}
          {draft.keyCleared ? (
            <DisabledControl
              name={CONNECT_KEEP_STORED_KEY}
              variant="ghost"
              reason={sharedReason}
              onClick={() => {
                onClearStoredKey(false);
              }}
            />
          ) : null}
        </div>

        <Field label={CONNECT_WEB_ADDRESS} labelStyle="mono" helper={CONNECT_WEB_ADDRESS_HELPER}>
          {(id, describedBy) => (
            <TextInput
              id={id}
              describedBy={describedBy}
              value={draft.webAddress ?? ""}
              onChange={onWebAddressChange}
            />
          )}
        </Field>

        {/* Checking the connection is a different subject from setting it, so a hairline closes
            the fields above rather than spacing alone. */}
        <div className="flex items-center gap-3 border-t border-border pt-4" aria-busy={testing}>
          <DisabledControl
            name={testing ? CONNECT_TESTING : CONNECT_TEST}
            reason={testReason}
            onClick={onTest}
          />
          {testing ? <Spinner /> : null}
          <TestResult test={test} />
        </div>
      </div>
    </SectionCard>
  );
}

function RecordedLines({
  stored,
  now,
}: Readonly<{
  stored: WhisparrSyncConnectionSettingsView | null;
  now: number;
}>) {
  if (stored === null) {
    return null;
  }
  const lines = describeRecorded(stored, now);
  return (
    <div className="space-y-1">
      <div>
        <StatusText kind={stored.recordedVersion === null ? "muted" : "success"}>
          {lines.version}
        </StatusText>
      </div>
      <div>
        <StatusText kind="muted">{lines.reachable}</StatusText>
      </div>
    </div>
  );
}

/**
 * The widest wording the key pill draws, measured against the host's own stylesheet, and the offset
 * it is inset by. The host's `pr-*` scale stops short of their sum, so the field's right padding is
 * an inline value and lives here with the pill it has to clear.
 */
const KEY_PILL_WIDTH_PX = 118;
const KEY_PILL_OFFSET_PX = 8;
const KEY_FIELD_PADDING_RIGHT_PX = KEY_PILL_WIDTH_PX + KEY_PILL_OFFSET_PX + 8;

// The API key field, with whether a key is stored drawn on the field's own right edge.
function KeyStateField({
  id,
  describedBy,
  value,
  storedKeyIsSet,
  onChange,
}: Readonly<{
  /** The id the enclosing `Field` owns, so the label names this input. */
  id: string;
  describedBy: string | undefined;
  value: string;
  /** Whether a key is stored, or null while that has not been read. */
  storedKeyIsSet: boolean | null;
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
        style={{ paddingRight: `${KEY_FIELD_PADDING_RIGHT_PX}px` }}
        // Browsers ignore `off` on a password field and fill it with a credential saved for this
        // origin, which here is the password the user signs in to Cove with. A filled field reads
        // as a typed key, so the page offers to save it and a press would store it as the Whisparr
        // key. `new-password` is the value that suppresses that fill.
        autoComplete="new-password"
      />
      {storedKeyIsSet === null ? null : (
        // `-translate-y-1/2` sets `translate`, not `transform`. The pill takes no pointer events, so
        // a press over it reaches the field beneath.
        <span className="pointer-events-none absolute top-1/2 right-2 -translate-y-1/2">
          <StatusPill
            variant={storedKeyIsSet ? "green" : "gray"}
            icon={<StateGlyph iconKey={storedKeyIsSet ? "check" : "circleDashed"} />}
          >
            {storedKeyIsSet ? KEY_IS_SET : KEY_NOT_STORED}
          </StatusPill>
        </span>
      )}
    </div>
  );
}

// What the next save would do to the key, which is a different statement from what is stored. Each
// state is a distinct sentence, so nothing here is signalled by colour alone.
function KeyIntent({ draft }: Readonly<{ draft: SettingsDraft }>) {
  if (draft.keyCleared) {
    return <StatusText kind="warning">{KEY_WILL_BE_REMOVED_ON_SAVE}</StatusText>;
  }
  if (draft.apiKey !== "") {
    return <StatusText kind="muted">{NEW_KEY_WILL_BE_SAVED}</StatusText>;
  }
  return null;
}

function TestResult({ test }: Readonly<{ test: TransientTest }>) {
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
