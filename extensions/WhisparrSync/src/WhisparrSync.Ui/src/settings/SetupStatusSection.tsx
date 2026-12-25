/**
 * The setup card. Until the setup is ready it shows three numbered steps, each done, current or
 * upcoming, and holds the controls of the current one. Once ready it names the connected Whisparr,
 * the import webhook's state and any check that warns. Cove changes nothing in Whisparr until then,
 * so this card comes first.
 */
import { useId, type ReactNode } from "react";
import { TriangleAlert } from "lucide-react";
import {
  HELPER_CLASS,
  HueText,
  hueColor,
  SectionCard,
  StatusPill,
  StatusText,
  SUBTITLE_CLASS,
  useLightScheme,
  VALUE_MONO_CLASS,
} from "@cove-extensions/ui-shared";

import type {
  CallbackView,
  SetupCheckItem,
  SetupCheckKind,
  WhisparrSyncSettingsView,
} from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { useKeptFocus } from "../common/lib/useKeptFocus";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { StateGlyph } from "../common/ui/StateGlyph";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import {
  READ_IS_STALE,
  SETUP_CHECK_AGAIN,
  SETUP_CHECK_AGAIN_FAILED,
  SETUP_CHECK_NAME,
  SETUP_COULD_NOT_BE_READ,
  SETUP_FAILED,
  SETUP_IS_BEING_CHECKED,
  SETUP_NEEDS_VIDEOS_VIEW,
  SETUP_READY,
  SETUP_TITLE,
  SETUP_WARNING,
  WAITING_FOR_WHISPARR,
  setupPassedChecks,
} from "../common/ui/copy";
import { OFF_SCREEN } from "../common/ui/offScreen";
import { DISCLOSURE_SUMMARY_CLASS } from "../common/ui/textRoles";
import { ConnectionFields, TestResult, type ConnectionFieldsProps } from "./ConnectionFields";
import {
  CONNECT_SAVE_FAILED,
  connectedInstanceSentence,
  lastReachableSentence,
  REGISTRATION_WOULD_LOCK_COVE_DOWN,
  setupCheckedSentence,
  LESS_PRIVATE_FORM_NOTE,
  SETUP_CONNECT,
  SETUP_CONNECTING,
  SETUP_STEP_CHECKS,
  SETUP_STEP_CONNECT,
  SETUP_STEP_DONE,
  SETUP_STEP_WEBHOOK,
  WEBHOOK_STATUS_NOT_READ,
  webhookReachedSentence,
} from "./settingsCopy";
import { testUnavailability, type TransientTest } from "./connectLogic";
import {
  describeRegistration,
  registrationRead,
  shouldShowLessPrivateFormNote,
} from "./registrationLogic";
import { describeInstant } from "./relativeTimeLogic";
import { SettingFix } from "./SettingFix";
import { fixableSetting, fixOutcome } from "./settingFixLogic";
import {
  isDrawnAsFailed,
  sentenceFor,
  setupSteps,
  whisparrBase,
  type SetupSteps,
  type StepState,
} from "./setupStatusLogic";
import type { UseSetupCheck } from "./useSetupCheck";
import { useSettingFix, type UseSettingFix } from "./useSettingFix";
import type { SaveState } from "./useSettingsDraft";

interface ConnectFormProps extends ConnectionFieldsProps {
  test: TransientTest;
  save: SaveState;
  /** Connect also registers the webhook, and that can turn on Cove's sign-in. */
  signInNote: boolean;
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

// The outcome is said here once the check it is about is gone, and in the check until then.
function CheckedSetup(props: Readonly<CheckedSetupProps>) {
  const { view } = props.setup;
  const fix = useSettingFix(view?.checkedAtUtc, props.settings.connection.address);
  const outcome = fix.answered === null ? null : fixOutcome(fix.answered, view?.items ?? []);
  const said = outcome === null || outcome.stillFails ? null : outcome;
  const line = useKeptFocus(said !== null, said !== null);
  return (
    <div>
      <CheckedSetupCard {...props} fix={fix} />
      <div ref={line} tabIndex={-1} className="outline-none">
        <OutcomeLine
          kind={said?.kind ?? "muted"}
          sentence={said?.sentence ?? null}
          whisparrBase={baseOf(props.settings)}
          className={said === null ? undefined : "mt-2"}
        />
      </div>
    </div>
  );
}

const baseOf = ({ webAddress, connection }: WhisparrSyncSettingsView) =>
  whisparrBase(webAddress, connection.address);

function CheckedSetupCard({
  setup,
  settings,
  now,
  registration,
  connectionControls,
  testAnswered,
  webhookForm,
  folderPrompts,
  fix,
}: Readonly<CheckedSetupProps & { fix: UseSettingFix }>) {
  // Check again would show a reading that the next read refuses again, so it is not offered.
  if (setup.refused) {
    return (
      <SectionCard title={SETUP_TITLE}>
        <div className="space-y-3">
          <ReadFailed sentence={SETUP_NEEDS_VIDEOS_VIEW} />
          {connectionControls}
        </div>
      </SectionCard>
    );
  }
  const { view } = setup;
  const items = view?.items ?? [];
  const steps = setupSteps(items);
  const region = deriveAsyncRegionState(setup.read);
  const checkAgain = <CheckAgain setup={setup} fix={fix} />;
  const base = baseOf(settings);
  const reasonOf = (item: SetupCheckItem, lead: boolean) => {
    const setting = fixableSetting(item);
    return setting === null ? (
      <Reason
        item={item}
        address={settings.connection.address}
        whisparrBase={base}
        failed={lead && isDrawnAsFailed(item)}
      />
    ) : (
      <SettingFix
        setting={setting}
        items={items}
        checking={setup.checking}
        whisparrBase={base}
        fix={fix}
      />
    );
  };
  const leadOf = (kind: SetupCheckKind) => {
    const item = items.find((candidate) => candidate.kind === kind);
    return item === undefined ? null : reasonOf(item, true);
  };
  const ready = view?.ready === true;
  const checkedAt = view === null ? null : describeInstant(view.checkedAtUtc, now);
  // The connection and webhook steps each test through their own control. Check again is offered
  // where nothing else runs the checks: on the ready card, in the checks step, and where no
  // reading arrived to show a step at all.
  const checkAgainInHeader = ready || region.status === "failed" || region.status === "empty";

  const connected = connectedInstanceSentence(
    settings.connection.recordedVersion,
    settings.connection.address,
  );

  return (
    <SectionCard
      title={ready ? SETUP_READY : SETUP_TITLE}
      badge={
        ready ? (
          <HueText hue="green">
            <StateGlyph iconKey="check" className="h-5 w-5" />
          </HueText>
        ) : undefined
      }
      headerRight={checkAgainInHeader ? checkAgain : undefined}
    >
      {/* With no result on screen, the failed read's own sentence already says so. */}
      {setup.checkFailed && view !== null ? (
        <div>
          <StatusText kind="error">{SETUP_CHECK_AGAIN_FAILED}</StatusText>
        </div>
      ) : null}
      <AsyncRegion
        state={region}
        // The connection fields stay under the sentence while a saved connection is checked again.
        reading={
          <div className="space-y-3">
            <StatusText kind="muted">{SETUP_IS_BEING_CHECKED}</StatusText>
            {connectionControls}
          </div>
        }
        outageNotice={<RefusalNotice reason={READ_IS_STALE} />}
        content={
          ready ? (
            <>
              {/* The two standing lines, at one size and one indent. */}
              <div className="space-y-1">
                <p className={HELPER_CLASS}>{connected}</p>
                <div className="flex flex-wrap items-baseline gap-x-2">
                  <RegistrationStatus registration={registration} now={now} />
                </div>
                {checkedAt === null ? null : (
                  <p className={HELPER_CLASS}>{setupCheckedSentence(checkedAt)}</p>
                )}
              </div>
              <ReadyChecks items={items} reasonOf={reasonOf} />
            </>
          ) : (
            <>
              <Steps
                steps={steps}
                failed={steps.currentFailed}
                details={{
                  connect: <StatusText kind="muted">{connected}</StatusText>,
                  webhook:
                    registration.view?.status === "registered" ? (
                      <StatusText kind="muted">
                        {webhookReachedSentence(registration.view.coveAddress)}
                      </StatusText>
                    ) : (
                      <RegistrationStatus registration={registration} now={now} />
                    ),
                }}
                leads={{
                  connect: testAnswered ? null : leadOf("connection"),
                  // The step's own body says what is missing.
                  webhook: webhookMissing(items) ? null : leadOf("callback"),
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
                    <CheckList items={steps.outstanding} reasonOf={reasonOf} />
                    {folderPrompts}
                    <div>{checkAgain}</div>
                  </>
                }
              />
            </>
          )
        }
        // Unreachable: every answer carries the checks. Given the failed node so that reaching it
        // states something.
        empty={<ReadFailed sentence={SETUP_COULD_NOT_BE_READ} />}
        failed={
          <div className="space-y-3">
            <ReadFailed sentence={SETUP_COULD_NOT_BE_READ} />
            {connectionControls}
          </div>
        }
      />
    </SectionCard>
  );
}

function ReadFailed({ sentence }: Readonly<{ sentence: string }>) {
  return (
    <p role="alert">
      <StatusText kind="error" size="sm">
        {sentence}
      </StatusText>
    </p>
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
  failed = false,
  details = {},
  leads = {},
  ...bodies
}: Readonly<{
  steps: SetupSteps;
  /** Whether a check of the current step failed. */
  failed?: boolean;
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
          failed={failed && steps[key] === "current"}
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

const FAILED_MARKER_CLASS = "border-2 bg-card";

const TITLE_CLASS: Record<StepState, string> = {
  done: "text-sm font-medium text-secondary",
  current: SUBTITLE_CLASS,
  upcoming: "text-sm font-medium text-muted",
};

function Step({
  number,
  title,
  state,
  failed,
  detail,
  lead,
  children,
}: Readonly<{
  number: number;
  title: string;
  state: StepState;
  failed: boolean;
  detail: ReactNode;
  lead: ReactNode;
  children: ReactNode;
}>) {
  const current = state === "current";
  const failedColor = hueColor("red", useLightScheme());
  return (
    <li
      aria-current={current ? "step" : undefined}
      className={`flex items-start gap-3 rounded-xl px-3 ${
        current ? "border border-border bg-card py-3" : "py-1"
      }`}
    >
      <span
        className={`flex h-7 w-7 shrink-0 items-center justify-center rounded-full text-sm font-semibold ${failed ? FAILED_MARKER_CLASS : MARKER_CLASS[state]}`}
        style={failed ? { color: failedColor, borderColor: failedColor } : undefined}
      >
        {state === "done" ? <Marked glyph="check" text={SETUP_STEP_DONE} /> : null}
        {failed ? <Marked glyph="ban" text={SETUP_FAILED} /> : null}
        {state === "done" || failed ? null : number}
      </span>
      <div className="min-w-0 flex-1 space-y-3">
        <div>
          <div className="flex flex-wrap items-baseline gap-x-2">
            <h4 className={`leading-7 ${TITLE_CLASS[state]}`}>{title}</h4>
            {detail}
          </div>
          {lead}
        </div>
        {children}
      </div>
    </li>
  );
}

// A marker glyph, and the word it stands for where the glyph is not read.
function Marked({ glyph, text }: Readonly<{ glyph: "check" | "ban"; text: string }>) {
  return (
    <>
      <StateGlyph iconKey={glyph} />
      <span style={OFF_SCREEN}>{text}</span>
    </>
  );
}

function ConnectForm({ test, save, signInNote, onConnect, ...fields }: Readonly<ConnectFormProps>) {
  const resultId = useId();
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
        <ConnectionFields {...fields} test={test} resultId={resultId} />
      </fieldset>
      {signInNote ? <RefusalNotice reason={REGISTRATION_WOULD_LOCK_COVE_DOWN} /> : null}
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

function CheckAgain({ setup, fix }: Readonly<{ setup: UseSetupCheck; fix: UseSettingFix }>) {
  const waiting = fix.fixing === null ? null : WAITING_FOR_WHISPARR;
  return (
    <div className="flex items-center gap-3" aria-busy={setup.checking}>
      <DisabledControl
        name={SETUP_CHECK_AGAIN}
        variant="ghost"
        reason={setup.checking ? SETUP_IS_BEING_CHECKED : waiting}
        busy={setup.checking}
        onClick={() => {
          fix.forget();
          setup.checkAgain();
        }}
      />
    </div>
  );
}

type ReasonOf = (item: SetupCheckItem, lead: boolean) => ReactNode;

function ReadyChecks({
  items,
  reasonOf,
}: Readonly<{
  items: readonly SetupCheckItem[];
  reasonOf: ReasonOf;
}>) {
  const passed = items.filter((item) => item.state === "passed");
  return (
    <>
      <CheckList items={items.filter((item) => item.state === "warning")} reasonOf={reasonOf} />
      {passed.length === 0 ? null : (
        <details>
          <summary className={DISCLOSURE_SUMMARY_CLASS}>{setupPassedChecks(passed.length)}</summary>
          <ul className="mt-3 grid list-none grid-cols-1 gap-2 md:grid-cols-2">
            {passed.map((item) => (
              <li key={keyOf(item)} className="flex min-w-0 items-center gap-2 text-sm">
                <HueText hue="green">
                  <StateGlyph iconKey="check" />
                </HueText>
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

const webhookMissing = (items: readonly SetupCheckItem[]) =>
  items.some((item) => item.kind === "callback" && item.reason === "notRegistered");

// A check can hold one row per folder, so its kind alone does not key a row.
const keyOf = (item: SetupCheckItem) => `${item.kind}:${item.subject ?? ""}`;

/** One row per check: its name and what to change. */
function CheckList({
  items,
  reasonOf,
}: Readonly<{ items: readonly SetupCheckItem[]; reasonOf: ReasonOf }>) {
  return items.length === 0 ? null : (
    <ul className="list-none space-y-3">
      {items.map((item) => (
        <li key={keyOf(item)} className="space-y-1">
          <div className="flex flex-wrap items-center gap-2">
            <CheckPill item={item} />
            <span className={SUBTITLE_CLASS}>{SETUP_CHECK_NAME[item.kind]}</span>
            <Subject item={item} />
          </div>
          {reasonOf(item, false)}
        </li>
      ))}
    </ul>
  );
}

function CheckPill({ item }: Readonly<{ item: SetupCheckItem }>) {
  if (isDrawnAsFailed(item)) {
    return (
      <StatusPill variant="red" shape="tag" icon={<StateGlyph iconKey="ban" />}>
        {SETUP_FAILED}
      </StatusPill>
    );
  }
  return item.state === "warning" ? (
    <StatusPill
      variant="amber"
      shape="tag"
      icon={<TriangleAlert className="h-3.5 w-3.5" aria-hidden="true" />}
    >
      {SETUP_WARNING}
    </StatusPill>
  ) : null;
}

/**
 * What to change. A place in Whisparr's settings that it names links to that page.
 *
 * @param failed whether this is the lead of a step that failed, which is drawn as a failure
 */
function Reason({
  item,
  address,
  whisparrBase,
  failed,
}: Readonly<{ item: SetupCheckItem; address: string; whisparrBase: string; failed: boolean }>) {
  const sentence = sentenceFor(item, address);
  if (sentence === null) return null;
  const placed = <PlaceSentence sentence={sentence} whisparrBase={whisparrBase} />;
  return failed ? (
    <p>
      <StatusText kind="error">{placed}</StatusText>
    </p>
  ) : (
    <p className={HELPER_CLASS}>{placed}</p>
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
      outageNotice={<RefusalNotice reason={READ_IS_STALE} />}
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
        <div className="w-full">
          <RefusalNotice reason={LESS_PRIVATE_FORM_NOTE} />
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
  return when === null ? null : (
    <p>
      <StatusText kind="muted">{lastReachableSentence(when)}</StatusText>
    </p>
  );
}

function Subject({ item }: Readonly<{ item: SetupCheckItem }>) {
  return item.subject === null ? null : (
    <span className={`min-w-0 break-all ${VALUE_MONO_CLASS}`}>{item.subject}</span>
  );
}
