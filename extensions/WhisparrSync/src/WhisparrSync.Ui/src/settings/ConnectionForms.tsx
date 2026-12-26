/**
 * The two forms of the connection to Whisparr: the first run's, which tests and stores in one press,
 * and the stored connection's, with its test and the removal of its key.
 */
import { useId } from "react";

import { DisabledControl } from "../common/ui/DisabledControl";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { ConnectionFields, TestResult, type ConnectionFieldsProps } from "./ConnectionFields";
import {
  CONNECT_SAVE_FAILED,
  CONNECT_TEST,
  CONNECT_TESTING,
  REGISTRATION_WOULD_LOCK_COVE_DOWN,
  SETUP_CONNECT,
  SETUP_CONNECTING,
} from "./settingsCopy";
import { webAddressRefusal } from "./addressLogic";
import { testUnavailability, type TransientTest } from "./connectLogic";
import { testsStoredConnection } from "./settingsDraftLogic";
import type { SaveState } from "./useSettingsDraft";

interface ConnectFormProps extends ConnectionFieldsProps {
  test: TransientTest;
  save: SaveState;
  /** Connect also registers the webhook, and that can turn on Cove's sign-in. */
  signInNote: boolean;
  onConnect: () => void;
}

export function ConnectForm({
  test,
  save,
  signInNote,
  onConnect,
  ...fields
}: Readonly<ConnectFormProps>) {
  const resultId = useId();
  const connecting = test.phase === "running" || save.status === "saving";
  // Connect also saves the web address.
  const reason =
    testUnavailability({
      running: connecting,
      address: fields.draft.address,
      apiKey: fields.draft.apiKey,
      testsStored: false,
    }) ?? webAddressRefusal(fields.draft.webAddress);

  return (
    <>
      {/* What is stored is the pair the test ran with, so an edit made meanwhile would be lost. */}
      <fieldset disabled={connecting} className="min-w-0 space-y-4">
        <ConnectionFields {...fields} test={test} resultId={resultId} />
      </fieldset>
      {signInNote && <RefusalNotice reason={REGISTRATION_WOULD_LOCK_COVE_DOWN} coveLinks />}
      <div className="flex flex-wrap items-center gap-3" aria-busy={connecting}>
        <DisabledControl
          name={connecting ? SETUP_CONNECTING : SETUP_CONNECT}
          reason={reason}
          busy={connecting}
          showReason
          onClick={onConnect}
        />
        {/* A save follows only a test that connected, so its failure replaces that result. */}
        <TestResult
          test={test}
          id={resultId}
          failure={save.status === "failed" ? CONNECT_SAVE_FAILED : null}
        />
      </div>
    </>
  );
}

interface ConnectionControlsProps extends ConnectionFieldsProps {
  test: TransientTest;
  onClearStoredKey: (cleared: boolean) => void;
  onTest: () => void;
}

export function ConnectionControls({
  test,
  onClearStoredKey,
  onTest,
  ...fields
}: Readonly<ConnectionControlsProps>) {
  const { settings, draft } = fields;
  const resultId = useId();
  const testing = test.phase === "running";
  const testReason = testUnavailability({
    running: testing,
    address: draft.address,
    apiKey: draft.apiKey,
    testsStored: testsStoredConnection(settings, draft),
  });

  return (
    <>
      <ConnectionFields
        {...fields}
        test={test}
        resultId={resultId}
        onClearStoredKey={onClearStoredKey}
      />

      <div className="flex flex-wrap items-center gap-3" aria-busy={testing}>
        <DisabledControl
          name={testing ? CONNECT_TESTING : CONNECT_TEST}
          variant="ghost"
          reason={testReason}
          busy={testing}
          onClick={onTest}
        />
        <TestResult test={test} id={resultId} />
      </div>
    </>
  );
}
