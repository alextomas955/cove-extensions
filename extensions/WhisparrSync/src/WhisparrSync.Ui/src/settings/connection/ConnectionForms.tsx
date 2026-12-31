import { useId } from "react";

import { DisabledControl } from "../../common/ui/DisabledControl";
import { RefusalNotice } from "../../common/ui/RefusalNotice";
import { OutcomeLine, type Outcome } from "../../common/ui/OutcomeLine";
import { ConnectionFields, type ConnectionFieldsProps } from "./ConnectionFields";
import {
  CONNECT_SAVE_FAILED,
  CONNECT_TEST,
  CONNECT_TESTING,
  SETUP_CONNECT,
  SETUP_CONNECTING,
} from "./connectionCopy";
import { REGISTRATION_WOULD_LOCK_COVE_DOWN } from "../settingsCopy";
import { webAddressRefusal } from "../address";
import { hasFailed } from "../changeFailure";
import { testUnavailability, testOutcome } from "./connectionTest";
import { testsStoredConnection } from "../settingsDraft";
import type { UseSettingsDraft } from "../useSettingsDraft";

interface ConnectFormProps extends ConnectionFieldsProps {
  /** Connect also registers the webhook, and that can turn on Cove's sign-in. */
  signInNote: boolean;
  onConnect: () => void;
}

export function ConnectForm({
  settings,
  form,
  pauseIsHeld,
  signInNote,
  onConnect,
}: Readonly<ConnectFormProps>) {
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
        <ConnectionFields
          settings={settings}
          form={form}
          pauseIsHeld={pauseIsHeld}
          resultId={resultId}
        />
      </fieldset>
      {signInNote && <RefusalNotice reason={REGISTRATION_WOULD_LOCK_COVE_DOWN} />}
      <div className="flex flex-wrap items-center gap-3" aria-busy={connecting}>
        <DisabledControl
          name={connecting ? SETUP_CONNECTING : SETUP_CONNECT}
          reason={reason}
          // While the test runs, the spinner is in its result line.
          busy={form.savePress.kind === "inFlight"}
          showReason={!connecting}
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

export function ConnectionControls({
  settings,
  form,
  pauseIsHeld,
}: Readonly<ConnectionFieldsProps>) {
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
      <ConnectionFields
        settings={settings}
        form={form}
        pauseIsHeld={pauseIsHeld}
        resultId={resultId}
      />

      <div className="flex flex-wrap items-center gap-3" aria-busy={testing}>
        <DisabledControl
          name={testing ? CONNECT_TESTING : CONNECT_TEST}
          variant="ghost"
          reason={testReason}
          onClick={form.test}
        />
        <TestResult form={form} id={resultId} />
      </div>
    </>
  );
}

/**
 * The region is always mounted, so an answer is announced.
 *
 * @param failure a failure after the test, such as a save, which replaces its answer
 */
function TestResult({
  form,
  id,
  failure = null,
}: Readonly<{ form: UseSettingsDraft; id: string; failure?: string | null }>) {
  const outcome: Outcome | null =
    failure === null
      ? testOutcome(form.testPress, form.draft.address)
      : { mark: "problem", sentence: failure };
  return (
    <div id={id}>
      <OutcomeLine outcome={outcome} />
    </div>
  );
}
