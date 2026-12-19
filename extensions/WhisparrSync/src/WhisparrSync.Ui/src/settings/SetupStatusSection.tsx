/**
 * The setup card. Until the setup is ready it shows three numbered steps, each done, current or
 * upcoming, and holds the controls of the current one. Once ready it names the connected Whisparr,
 * the import webhook's state and any check that warns. Cove changes nothing in Whisparr until then,
 * so this card comes first.
 */
import type { ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { SectionCard, Spinner, StatusPill, StatusText } from "@cove-extensions/ui-shared";

import {
  whisparrSyncGetWhisparrHealthOptions,
  type CallbackView,
  type SetupCheckItem,
  type SetupCheckKind,
  type WhisparrSyncSettingsView,
} from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { StateGlyph } from "../common/ui/StateGlyph";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import {
  READ_IS_STALE,
  SETUP_CHECK_AGAIN,
  SETUP_CHECK_AGAIN_FAILED,
  SETUP_CHECK_NAME,
  SETUP_COULD_NOT_BE_READ,
  SETUP_IS_BEING_CHECKED,
  SETUP_READY,
  SETUP_TITLE,
  SETUP_WARNING,
  setupPassedChecks,
} from "../common/ui/copy";
import { ConnectionFields, TestResult, type ConnectionFieldsProps } from "./ConnectionFields";
import {
  CONNECT_SAVE_FAILED,
  connectedInstanceSentence,
  HEALTH_NO_ISSUES,
  lastReachableSentence,
  LESS_PRIVATE_FORM_NOTE,
  OPEN_WHISPARR_SETTINGS,
  SETUP_CONNECT,
  SETUP_STEP_CHECKS,
  SETUP_STEP_CONNECT,
  SETUP_STEP_DONE,
  SETUP_STEP_WEBHOOK,
  WEBHOOK_STATUS_NOT_READ,
} from "./settingsCopy";
import { testUnavailability, type TransientTest } from "./connectLogic";
import {
  describeRegistration,
  registrationRead,
  shouldShowLessPrivateFormNote,
} from "./registrationLogic";
import { describeInstant } from "./relativeTimeLogic";
import {
  sentenceFor,
  setupSteps,
  whisparrSettingsHref,
  type SetupSteps,
  type StepState,
} from "./setupStatusLogic";
import type { UseSetupCheck } from "./useSetupCheck";
import type { SaveState } from "./useSettingsDraft";
import { WhisparrHealthSection } from "./WhisparrHealthSection";

interface ConnectFormProps extends ConnectionFieldsProps {
  test: TransientTest;
  save: SaveState;
  onConnect: () => void;
}

interface CheckedSetupProps {
  setup: UseSetupCheck;
  settings: WhisparrSyncSettingsView;
  /** The instant the last test's and the last import's ages are measured from. */
  now: number;
  /** The import webhook's status as last read. */
  registration: RegistrationRead;
  /** Drawn in the connection step while it is current, or null. */
  connectionControls: ReactNode;
  /** A Test answer is on screen beside the connection controls, and states the failure itself. */
  testAnswered: boolean;
  /** Drawn in the webhook step while it is current, or null. */
  webhookForm: ReactNode;
  /** Drawn in the checks step while a root folder check asks for a path, or null. */
  folderPrompts: ReactNode;
}

interface RegistrationRead {
  view: CallbackView | null;
  readFailed: boolean;
}

/** `connect` while no connection is stored, so the first step holds the connection form. */
export type SetupStatusSectionProps = { connect: ConnectFormProps } | CheckedSetupProps;

export function SetupStatusSection(props: Readonly<SetupStatusSectionProps>) {
  if ("connect" in props) {
    const steps = setupSteps([]);
    return (
      <SectionCard title={SETUP_TITLE}>
        <Steps steps={steps} connect={<ConnectForm {...props.connect} />} />
      </SectionCard>
    );
  }
  return <CheckedSetup {...props} />;
}

function CheckedSetup({
  setup,
  settings,
  now,
  registration,
  connectionControls,
  testAnswered,
  webhookForm,
  folderPrompts,
}: Readonly<CheckedSetupProps>) {
  const health = useQuery(whisparrSyncGetWhisparrHealthOptions());
  const { view } = setup;
  const items = view?.items ?? [];
  const steps = setupSteps(items);
  const checkAgain = <CheckAgain setup={setup} />;
  const leadOf = (kind: SetupCheckKind) => {
    const item = items.find((candidate) => candidate.kind === kind);
    return item === undefined ? null : (
      <Reason item={item} settings={settings} className="text-xs text-secondary" />
    );
  };

  const connected = connectedInstanceSentence(
    settings.connection.recordedVersion,
    settings.connection.address,
  );

  let title = SETUP_TITLE;
  let description: string | undefined;
  if (view?.ready === true) {
    const noHealthIssues = health.data?.outcome === "read" && health.data.messages.length === 0;
    title = SETUP_READY;
    description = noHealthIssues ? `${connected} ${HEALTH_NO_ISSUES}` : connected;
  }

  return (
    <SectionCard
      title={title}
      description={description}
      badge={
        view?.ready === true ? (
          <span className="text-green-400">
            <StateGlyph iconKey="check" className="h-5 w-5" />
          </span>
        ) : undefined
      }
      headerRight={checkAgain}
    >
      {/* With no result on screen, the failed read's own sentence already says so. */}
      {setup.checkFailed && view !== null ? (
        <div>
          <StatusText kind="error">{SETUP_CHECK_AGAIN_FAILED}</StatusText>
        </div>
      ) : null}
      <AsyncRegion
        state={deriveAsyncRegionState(setup.read)}
        // The connection fields stay under the sentence while a saved connection is checked again.
        reading={
          <div className="space-y-3">
            <StatusText kind="muted">{SETUP_IS_BEING_CHECKED}</StatusText>
            {connectionControls}
          </div>
        }
        outageNotice={<StatusText kind="error">{READ_IS_STALE}</StatusText>}
        content={
          view?.ready === true ? (
            <>
              <div className="flex flex-wrap items-baseline gap-x-2">
                <RegistrationStatus registration={registration} now={now} />
              </div>
              <ReadyChecks items={items} settings={settings} health={<WhisparrHealthSection />} />
            </>
          ) : (
            <>
              <Steps
                steps={steps}
                details={{
                  connect: <StatusText kind="muted">{connected}</StatusText>,
                  webhook: <RegistrationStatus registration={registration} now={now} />,
                }}
                leads={{
                  connect: testAnswered ? null : leadOf("connection"),
                  webhook: leadOf("callback"),
                }}
                connect={
                  <>
                    {connectionUnreachable(items) ? (
                      <LastReachable settings={settings} now={now} />
                    ) : null}
                    {connectionControls}
                  </>
                }
                webhook={webhookForm}
                checks={
                  <>
                    <CheckList items={steps.outstanding} settings={settings} />
                    {folderPrompts}
                  </>
                }
              />
              {/* While the connection fails the health read fails too, and the step says why. */}
              {steps.connect === "current" ? null : <WhisparrHealthSection />}
            </>
          )
        }
        // Unreachable: every answer carries the checks. Given the failed node so that reaching it
        // states something.
        empty={<StatusText kind="error">{SETUP_COULD_NOT_BE_READ}</StatusText>}
        failed={
          <div className="space-y-3">
            <StatusText kind="error">{SETUP_COULD_NOT_BE_READ}</StatusText>
            {connectionControls}
          </div>
        }
      />
    </SectionCard>
  );
}

const STEPS = [
  { key: "connect", title: SETUP_STEP_CONNECT },
  { key: "webhook", title: SETUP_STEP_WEBHOOK },
  { key: "checks", title: SETUP_STEP_CHECKS },
] as const;

type StepKey = (typeof STEPS)[number]["key"];

/**
 * The steps in order. Only the current step draws its lead and body, and only a done step its
 * detail.
 */
function Steps({
  steps,
  details = {},
  leads = {},
  ...bodies
}: Readonly<{
  steps: SetupSteps;
  details?: Partial<Record<StepKey, ReactNode>>;
  leads?: Partial<Record<StepKey, ReactNode>>;
  connect?: ReactNode;
  webhook?: ReactNode;
  checks?: ReactNode;
}>) {
  return (
    <ol className="list-none space-y-1">
      {STEPS.map(({ key, title }, index) => (
        <Step
          key={key}
          number={index + 1}
          title={title}
          state={steps[key]}
          detail={steps[key] === "done" ? details[key] : null}
          lead={steps[key] === "current" ? leads[key] : null}
        >
          {steps[key] === "current" ? bodies[key] : null}
        </Step>
      ))}
    </ol>
  );
}

const MARKER_CLASS: Record<StepState, string> = {
  done: "bg-green-600 text-white",
  current: "bg-accent text-white",
  upcoming: "border border-border bg-card text-muted",
};

const TITLE_CLASS: Record<StepState, string> = {
  done: "text-secondary",
  current: "font-semibold text-foreground",
  upcoming: "text-muted",
};

function Step({
  number,
  title,
  state,
  detail,
  lead,
  children,
}: Readonly<{
  number: number;
  title: string;
  state: StepState;
  detail: ReactNode;
  lead: ReactNode;
  children: ReactNode;
}>) {
  const current = state === "current";
  return (
    <li
      aria-current={current ? "step" : undefined}
      className={`flex items-start gap-3 rounded-xl px-3 ${
        current ? "border border-border bg-card py-3" : "py-1"
      }`}
    >
      <span
        className={`flex h-7 w-7 shrink-0 items-center justify-center rounded-full text-sm font-semibold ${MARKER_CLASS[state]}`}
      >
        {state === "done" ? (
          <>
            <StateGlyph iconKey="check" />
            <span className="sr-only">{SETUP_STEP_DONE}</span>
          </>
        ) : (
          number
        )}
      </span>
      <div className="min-w-0 flex-1 space-y-3">
        <div>
          <div className="flex flex-wrap items-baseline gap-x-2">
            <h4 className={`text-sm leading-7 ${TITLE_CLASS[state]}`}>{title}</h4>
            {detail}
          </div>
          {lead}
        </div>
        {children}
      </div>
    </li>
  );
}

function ConnectForm({ test, save, onConnect, ...fields }: Readonly<ConnectFormProps>) {
  const connecting = test.phase === "running" || save.status === "saving";
  const reason = testUnavailability({
    running: connecting,
    address: fields.draft.address,
    apiKey: fields.draft.apiKey,
    testsStored: false,
  });

  return (
    <>
      {/* What is stored is the pair the test ran with, so an edit made meanwhile would be lost. */}
      <fieldset disabled={connecting} className="min-w-0 space-y-4">
        <ConnectionFields {...fields} />
      </fieldset>
      <div className="flex flex-wrap items-center gap-3" aria-busy={connecting}>
        <DisabledControl name={SETUP_CONNECT} reason={reason} onClick={onConnect} />
        {connecting ? <Spinner /> : null}
        {/* The control's own name already carries the reason, so it is announced once. */}
        {connecting || reason === null ? null : (
          <span aria-hidden="true">
            <StatusText kind="muted">{reason}</StatusText>
          </span>
        )}
        {/* A save follows only a test that connected, so its failure replaces that result. */}
        {save.status === "failed" ? (
          <StatusText kind="error">{CONNECT_SAVE_FAILED}</StatusText>
        ) : (
          <TestResult test={test} />
        )}
      </div>
    </>
  );
}

function CheckAgain({ setup }: Readonly<{ setup: UseSetupCheck }>) {
  return (
    <div className="flex items-center gap-3" aria-busy={setup.checking}>
      <DisabledControl
        name={SETUP_CHECK_AGAIN}
        variant="ghost"
        reason={setup.checking ? SETUP_IS_BEING_CHECKED : null}
        onClick={setup.checkAgain}
      />
      {setup.checking ? <Spinner /> : null}
    </div>
  );
}

function ReadyChecks({
  items,
  settings,
  health,
}: Readonly<{
  items: readonly SetupCheckItem[];
  settings: WhisparrSyncSettingsView;
  health: ReactNode;
}>) {
  const passed = items.filter((item) => item.state === "passed");
  return (
    <>
      <CheckList items={items.filter((item) => item.state === "warning")} settings={settings} />
      {health}
      {passed.length === 0 ? null : (
        <details>
          <summary className="cursor-pointer text-sm text-accent">
            {setupPassedChecks(passed.length)}
          </summary>
          <ul className="mt-3 grid list-none grid-cols-1 gap-2 md:grid-cols-2">
            {passed.map((item) => (
              <li key={keyOf(item)} className="flex min-w-0 items-center gap-2 text-sm">
                <span className="text-green-400">
                  <StateGlyph iconKey="check" />
                </span>
                <span className="text-foreground">{SETUP_CHECK_NAME[item.kind]}</span>
                <Subject item={item} />
              </li>
            ))}
          </ul>
        </details>
      )}
    </>
  );
}

// When Whisparr last answered matters only while it does not answer. A rejected key is an answer.
const connectionUnreachable = (items: readonly SetupCheckItem[]) =>
  items.some((item) => item.kind === "connection" && item.reason === "unreachable");

// A check can hold one row per folder, so its kind alone does not key a row.
const keyOf = (item: SetupCheckItem) => `${item.kind}:${item.subject ?? ""}`;

/** One row per check: its name and what to change. */
function CheckList({
  items,
  settings,
}: Readonly<{ items: readonly SetupCheckItem[]; settings: WhisparrSyncSettingsView }>) {
  return items.length === 0 ? null : (
    <ul className="list-none space-y-3">
      {items.map((item) => (
        <li key={keyOf(item)} className="space-y-1">
          <div className="flex flex-wrap items-center gap-2">
            {item.state === "warning" ? (
              <StatusPill variant="amber" shape="tag" icon={<StateGlyph iconKey="circleAlert" />}>
                {SETUP_WARNING}
              </StatusPill>
            ) : null}
            <span className="text-sm font-semibold text-foreground">
              {SETUP_CHECK_NAME[item.kind]}
            </span>
            <Subject item={item} />
          </div>
          <Reason item={item} settings={settings} />
        </li>
      ))}
    </ul>
  );
}

/** What to change, with a link to the Whisparr page that holds the setting where there is one. */
function Reason({
  item,
  settings,
  className = "text-sm text-secondary",
}: Readonly<{ item: SetupCheckItem; settings: WhisparrSyncSettingsView; className?: string }>) {
  const sentence = sentenceFor(item);
  if (sentence === null) return null;
  const href = whisparrSettingsHref(item.reason, settings.webAddress, settings.connection.address);
  return (
    <p className={className}>
      {sentence}
      {href === null ? null : (
        <>
          {" "}
          <a href={href} target="_blank" rel="noreferrer" className="text-accent hover:underline">
            {OPEN_WHISPARR_SETTINGS}
          </a>
        </>
      )}
    </p>
  );
}

/**
 * The import webhook's status as last read, with the note about where the secret travels when it
 * applies. Nothing while the read runs.
 */
function RegistrationStatus({
  registration,
  now,
}: Readonly<{ registration: RegistrationRead; now: number }>) {
  const { view, readFailed } = registration;
  const status = <RegisteredStatus view={view} now={now} />;
  return (
    <AsyncRegion
      state={deriveAsyncRegionState(registrationRead(view, readFailed))}
      reading={null}
      outageNotice={<StatusText kind="error">{READ_IS_STALE}</StatusText>}
      content={status}
      empty={status}
      failed={<StatusText kind="error">{WEBHOOK_STATUS_NOT_READ}</StatusText>}
    />
  );
}

function RegisteredStatus({ view, now }: Readonly<{ view: CallbackView | null; now: number }>) {
  if (view === null) return null;
  const described = describeRegistration(view, now);
  return (
    <>
      <StatusText kind={described.tone}>{described.sentence}</StatusText>
      {shouldShowLessPrivateFormNote(view) ? (
        <div role="note" className="w-full">
          <StatusText kind="warning">{LESS_PRIVATE_FORM_NOTE}</StatusText>
        </div>
      ) : null}
    </>
  );
}

function LastReachable({
  settings,
  now,
}: Readonly<{ settings: WhisparrSyncSettingsView; now: number }>) {
  const { lastReachableAtUtc } = settings.connection;
  const when = lastReachableAtUtc === null ? null : describeInstant(lastReachableAtUtc, now);
  return when === null ? null : <p className="text-sm text-muted">{lastReachableSentence(when)}</p>;
}

function Subject({ item }: Readonly<{ item: SetupCheckItem }>) {
  return item.subject === null ? null : (
    <span className="min-w-0 break-all font-mono text-sm text-primary">{item.subject}</span>
  );
}
