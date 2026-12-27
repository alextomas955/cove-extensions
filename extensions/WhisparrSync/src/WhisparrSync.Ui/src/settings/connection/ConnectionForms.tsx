/**
 * The two forms of the connection to Whisparr: the first run's, which tests and stores in one press,
 * and the stored connection's, with its test and the removal of its key.
 */
import { useId } from "react";

import { DisabledControl } from "../../common/ui/DisabledControl";
import { RefusalNotice } from "../../common/ui/RefusalNotice";
import { OutcomeLine, type StatusOutcome } from "../../common/ui/OutcomeLine";
import { ConnectionFields, type ConnectionFieldsProps } from "./ConnectionFields";
import {
  CONNECT_SAVE_FAILED,
  CONNECT_TEST,
  CONNECT_TESTING,
  SETUP_CONNECT,
  SETUP_CONNECTING,
} from "./connectionCopy";
import { REGISTRATION_WOULD_LOCK_COVE_DOWN } from "../settingsCopy";
import { webAddressRefusal } from "../addressLogic";
import { hasFailed } from "../changeFailureLogic";
import { testUnavailability, testOutcome } from "./connectLogic";
import { testsStoredConnection } from "../settingsDraftLogic";
import type { UseSettingsDraft } from "../useSettingsDraft";

interface ConnectFormProps extends ConnectionFieldsProps {
  /** Connect also registers the webhook, and that can turn on Cove's sign-in. */
  signInNote: boolean;
  onConnect: () => void;
}

export function ConnectForm({ settings, form, signInNote, onConnect }: Readonly<ConnectFormProps>) {
  const resultId = useId();
  const connecting = form.testPress.kind === "inFlight" || form.savePress.kind === "inFlight";
  // Connect also saves the web address.
  const reason =
    testUnavailability({
      running: connecting,
      address: form.draft.address,
      apiKey: form.draft.apiKey,
      testsStored: false,
    }) ?? webAddressRefusal(form.draft.webAddress);

  return (
    <>
      {/* What is stored is the pair the test ran with, so an edit made meanwhile would be lost. */}
      <fieldset disabled={connecting} className="min-w-0 space-y-4">
        <ConnectionFields settings={settings} form={form} resultId={resultId} />
      </fieldset>
      {signInNote && <RefusalNotice reason={REGISTRATION_WOULD_LOCK_COVE_DOWN} />}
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
          form={form}
          id={resultId}
          failure={hasFailed(form.savePress) ? CONNECT_SAVE_FAILED : null}
        />
      </div>
    </>
  );
}

export function ConnectionControls({ settings, form }: Readonly<ConnectionFieldsProps>) {
  const { draft } = form;
  const resultId = useId();
  const testing = form.testPress.kind === "inFlight";
  const testReason = testUnavailability({
    running: testing,
    address: draft.address,
    apiKey: draft.apiKey,
    testsStored: testsStoredConnection(settings, draft),
  });

  return (
    <>
      <ConnectionFields settings={settings} form={form} resultId={resultId} />

      <div className="flex flex-wrap items-center gap-3" aria-busy={testing}>
        <DisabledControl
          name={testing ? CONNECT_TESTING : CONNECT_TEST}
          variant="ghost"
          reason={testReason}
          busy={testing}
          onClick={form.test}
        />
        <TestResult form={form} id={resultId} />
      </div>
    </>
  );
}

/**
 * What the last test answered. The region is always mounted, so an answer is announced.
 *
 * @param failure a failure after the test, such as a save, which replaces its answer
 */
function TestResult({
  form,
  id,
  failure = null,
}: Readonly<{ form: UseSettingsDraft; id: string; failure?: string | null }>) {
  const outcome: StatusOutcome | null =
    failure === null
      ? testOutcome(form.testPress, form.draft.address)
      : { kind: "error", sentence: failure };
  return (
    <div id={id}>
      <OutcomeLine kind={outcome?.kind ?? "muted"} sentence={outcome?.sentence ?? null} />
    </div>
  );
}
