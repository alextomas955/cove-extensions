/**
 * The whole page while no connection is stored: the connection form, and what comes after it.
 *
 * Connect tests the typed pair and stores it only once Whisparr answers, so nothing is left for the
 * save bar and the bar is not drawn here.
 */
import type { ReactNode } from "react";
import { SectionCard, Spinner, StatusText } from "@cove-extensions/ui-shared";

import { DisabledControl } from "../common/ui/DisabledControl";
import { ConnectionFields, TestResult, type ConnectionFieldsProps } from "./ConnectionFields";
import {
  FIRST_RUN_CHECKS,
  FIRST_RUN_CHECKS_TITLE,
  FIRST_RUN_CONNECT,
  FIRST_RUN_CONNECT_HELPER,
  FIRST_RUN_DESCRIPTION,
  FIRST_RUN_TITLE,
  FIRST_RUN_WEBHOOK,
  FIRST_RUN_WEBHOOK_TITLE,
  settingsSaveFailedSentence,
} from "./settingsCopy";
import { testUnavailability, type TransientTest } from "./connectLogic";
import type { SaveState } from "./useSettingsDraft";

export interface FirstRunSectionProps extends ConnectionFieldsProps {
  test: TransientTest;
  save: SaveState;
  onConnect: () => void;
}

export function FirstRunSection({
  test,
  save,
  onConnect,
  ...fields
}: Readonly<FirstRunSectionProps>) {
  const connecting = test.phase === "running" || save.status === "saving";
  const reason = testUnavailability({
    running: connecting,
    address: fields.draft.address,
    apiKey: fields.draft.apiKey,
    testsStored: false,
  });

  return (
    <SectionCard title={FIRST_RUN_TITLE} description={FIRST_RUN_DESCRIPTION}>
      <ol className="list-none space-y-4">
        <Step number={1} title={FIRST_RUN_CONNECT} text={FIRST_RUN_CONNECT_HELPER}>
          {/* What is stored is the pair the test ran with, so an edit made meanwhile would be lost. */}
          <fieldset disabled={connecting} className="min-w-0 space-y-4">
            <ConnectionFields {...fields} />
          </fieldset>
          <div className="flex flex-wrap items-center gap-3" aria-busy={connecting}>
            <DisabledControl name={FIRST_RUN_CONNECT} reason={reason} onClick={onConnect} />
            {connecting ? <Spinner /> : null}
            <TestResult test={test} />
            {save.status === "failed" ? (
              <StatusText kind="error">{settingsSaveFailedSentence(save.message)}</StatusText>
            ) : null}
          </div>
        </Step>
        <Step number={2} title={FIRST_RUN_WEBHOOK_TITLE} text={FIRST_RUN_WEBHOOK} />
        <Step number={3} title={FIRST_RUN_CHECKS_TITLE} text={FIRST_RUN_CHECKS} />
      </ol>
    </SectionCard>
  );
}

/** One numbered step. The step with controls is the current one. */
function Step({
  number,
  title,
  text,
  children,
}: Readonly<{ number: number; title: string; text: string; children?: ReactNode }>) {
  const current = children !== undefined;
  return (
    <li
      aria-current={current ? "step" : undefined}
      className={`flex items-start gap-3 ${current ? "" : "border-t border-border pt-4"}`}
    >
      <span
        aria-hidden="true"
        className={`flex h-8 w-8 shrink-0 items-center justify-center rounded-full text-sm font-semibold ${
          current ? "bg-accent text-white" : "border border-border bg-card text-muted"
        }`}
      >
        {number}
      </span>
      <div className="min-w-0 flex-1 space-y-4">
        <div>
          <h4 className="text-sm font-semibold text-foreground">{title}</h4>
          <p className="mt-1 text-sm text-secondary">{text}</p>
        </div>
        {children}
      </div>
    </li>
  );
}
