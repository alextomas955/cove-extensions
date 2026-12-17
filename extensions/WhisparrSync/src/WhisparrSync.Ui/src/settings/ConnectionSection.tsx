/** The stored connection, the test of it, and the removal of its key. */
import { SectionCard, Spinner, StatusText } from "@cove-extensions/ui-shared";

import { DisabledControl } from "../common/ui/DisabledControl";
import { ConnectionFields, TestResult, type ConnectionFieldsProps } from "./ConnectionFields";
import {
  CONNECT_CLEAR_STORED_KEY,
  CONNECT_DESCRIPTION,
  CONNECT_KEEP_STORED_KEY,
  CONNECT_TEST,
  CONNECT_TESTING,
  CONNECT_TITLE,
  KEY_WILL_BE_REMOVED_ON_SAVE,
  NEW_KEY_WILL_BE_SAVED,
} from "./settingsCopy";
import { testUnavailability, type TransientTest } from "./connectLogic";
import { testsStoredConnection, type SettingsDraft } from "./settingsDraftLogic";

export interface ConnectionSectionProps extends ConnectionFieldsProps {
  test: TransientTest;
  onClearStoredKey: (cleared: boolean) => void;
  onTest: () => void;
}

export function ConnectionSection({
  test,
  onClearStoredKey,
  onTest,
  ...fields
}: Readonly<ConnectionSectionProps>) {
  const { settings, draft } = fields;
  const testing = test.phase === "running";
  const testReason = testUnavailability({
    running: testing,
    address: draft.address,
    apiKey: draft.apiKey,
    testsStored: testsStoredConnection(settings, draft),
  });

  return (
    <SectionCard title={CONNECT_TITLE} description={CONNECT_DESCRIPTION}>
      <ConnectionFields {...fields} />

      <div className="flex flex-wrap items-center gap-3" aria-busy={testing}>
        <DisabledControl
          name={testing ? CONNECT_TESTING : CONNECT_TEST}
          variant="ghost"
          reason={testReason}
          onClick={onTest}
        />
        {testing ? <Spinner /> : null}
        <TestResult test={test} />

        <div className="ml-auto flex flex-wrap items-center gap-3">
          <KeyIntent draft={draft} />
          <DisabledControl
            name={draft.keyCleared ? CONNECT_KEEP_STORED_KEY : CONNECT_CLEAR_STORED_KEY}
            variant="ghost"
            reason={null}
            onClick={() => {
              onClearStoredKey(!draft.keyCleared);
            }}
          />
        </div>
      </div>
    </SectionCard>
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
