/** The stored connection's fields, its test, and the removal of its key. */
import { useId } from "react";

import { DisabledControl } from "../common/ui/DisabledControl";
import { ConnectionFields, TestResult, type ConnectionFieldsProps } from "./ConnectionFields";
import { CONNECT_TEST, CONNECT_TESTING } from "./settingsCopy";
import { testUnavailability, type TransientTest } from "./connectLogic";
import { testsStoredConnection } from "./settingsDraftLogic";

export interface ConnectionControlsProps extends ConnectionFieldsProps {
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
