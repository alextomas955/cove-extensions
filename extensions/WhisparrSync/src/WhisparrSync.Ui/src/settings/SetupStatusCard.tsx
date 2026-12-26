/**
 * The first card of the page once a connection is stored. Until the setup is ready it shows the
 * numbered steps and holds the controls of the current one. Once ready it is the status: the
 * connected Whisparr, the last import, what Whisparr reports and any check that warns.
 */
import type { ReactNode } from "react";
import { HueText, SectionCard, StatusText } from "@cove-extensions/ui-shared";

import type { SetupCheckItem, SetupCheckKind, WhisparrSyncSettingsView } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { useKeptFocus } from "../common/lib/useKeptFocus";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { IN_TEXT_LINK_CLASS } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { StateGlyph } from "../common/ui/StateGlyph";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import {
  READ_IS_STALE,
  SETUP_CHECK_AGAIN,
  SETUP_CHECK_AGAIN_FAILED,
  SETUP_COULD_NOT_BE_READ,
  SETUP_IS_BEING_CHECKED,
  SETUP_STOPPED,
  SETUP_TITLE,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import {
  connectedInstanceSentence,
  connectedTitle,
  lastReachableSentence,
  LESS_PRIVATE_FORM_NOTE,
  NEXT_STEP,
  NEXT_STEP_SYNC,
  STATUS_TITLE,
  WEBHOOK_STATUS_NOT_READ,
  webhookReachedSentence,
} from "./settingsCopy";
import { hasFailed } from "./changeFailureLogic";
import {
  describeRegistration,
  registrationRead,
  shouldShowLessPrivateFormNote,
} from "./registrationLogic";
import { describeInstant } from "./relativeTimeLogic";
import { SettingFix } from "./SettingFix";
import { CheckList, PassedChecks, Reason } from "./SetupChecks";
import { SetupSteps } from "./SetupSteps";
import { fixableSetting, fixOutcome } from "./settingFixLogic";
import { isDrawnAsFailed, type SetupProgress } from "./setupStatusLogic";
import type { UseRegistration } from "./useRegistration";
import type { UseSetupCheck } from "./useSetupCheck";
import { useSettingFix, type UseSettingFix } from "./useSettingFix";
import { WhisparrMessages } from "./WhisparrMessages";

interface SetupStatusCardProps {
  setup: UseSetupCheck;
  /** Where the reading of `setup` puts the person. */
  steps: SetupProgress;
  settings: WhisparrSyncSettingsView;
  /** Where a browser opens Whisparr, for the sentences that name a page of it. */
  whisparrBase: string;
  /** The instant the last test's and the last import's ages are measured from. */
  now: number;
  /** The import webhook's status as last read. */
  registration: Registration;
  /** Drawn in the connection step while it is current, or null. */
  connectionControls: ReactNode;
  /** A Test answer is on screen beside the connection controls, and states the failure itself. */
  testAnswered: boolean;
  /** Drawn in the webhook step while it is current, or null. */
  webhookForm: ReactNode;
  /** Drawn in the checks step while a root folder check asks for a path, or null. */
  folderPrompts: ReactNode;
  /** Moves to the library sync, which the status names while no sync ever ran, or null. */
  onGoToSync: (() => void) | null;
}

type Registration = Pick<UseRegistration, "view" | "readFailed">;

// The outcome is said here once the check it is about is gone, and in the check until then.
export function SetupStatusCard(props: Readonly<SetupStatusCardProps>) {
  const { view } = props.setup;
  const fix = useSettingFix(view?.checkedAtUtc, props.settings.connection.address);
  const outcome = fixOutcome(fix.press, view?.items ?? []);
  const said = outcome === null || outcome.stillFails ? null : outcome;
  const line = useKeptFocus(said !== null, said !== null);
  return (
    <div>
      <Card {...props} fix={fix} />
      <div ref={line} tabIndex={-1} className="outline-none">
        <OutcomeLine
          kind={said?.kind ?? "muted"}
          sentence={said?.sentence ?? null}
          whisparrBase={props.whisparrBase}
          className={said === null ? undefined : "mt-2"}
          coveLinks
        />
      </div>
    </div>
  );
}

/** The id of the element that holds the Library sync card. */
export const LIBRARY_SYNC_ID = "whisparr-library-sync";

function Card({
  setup,
  steps,
  settings,
  whisparrBase,
  now,
  registration,
  connectionControls,
  testAnswered,
  webhookForm,
  folderPrompts,
  onGoToSync,
  fix,
}: Readonly<SetupStatusCardProps & { fix: UseSettingFix }>) {
  // Check again would show a reading that the next read refuses again, so it is not offered.
  if (setup.state.kind === "notPermitted") {
    return (
      <SectionCard title={SETUP_TITLE}>
        <div className="space-y-3">
          <ReadFailed sentence={setup.state.sentence} />
          {connectionControls}
        </div>
      </SectionCard>
    );
  }
  const { view } = setup;
  const items = view?.items ?? [];
  const region = deriveAsyncRegionState(setup.read);
  const checkAgain = <CheckAgain setup={setup} fix={fix} />;
  const reasonOf = (item: SetupCheckItem, lead = false) => {
    const setting = fixableSetting(item);
    return setting === null ? (
      <Reason
        item={item}
        address={settings.connection.address}
        whisparrBase={whisparrBase}
        failed={lead && isDrawnAsFailed(item)}
      />
    ) : (
      <SettingFix
        setting={setting}
        items={items}
        checking={setup.press.kind === "inFlight"}
        whisparrBase={whisparrBase}
        fix={fix}
      />
    );
  };
  const leadOf = (kind: SetupCheckKind) => {
    const item = items.find((candidate) => candidate.kind === kind);
    return item === undefined ? null : reasonOf(item, true);
  };
  if (view?.ready === true) {
    const noImportYet =
      registration.view?.status === "registered" && registration.view.lastImportAtUtc === null;
    return (
      <ReadyCard version={settings.connection.recordedVersion} checkAgain={checkAgain}>
        {hasFailed(setup.press) && (
          <p>
            <StatusText kind="error" size="sm">
              {SETUP_CHECK_AGAIN_FAILED}
            </StatusText>
          </p>
        )}
        {region.outage && <RefusalNotice reason={READ_IS_STALE} coveLinks />}
        <RegistrationStatus
          registration={registration}
          now={now}
          size="sm"
          // The next step says more than that no import arrived.
          sentenceShown={onGoToSync === null || !noImportYet}
        />
        {onGoToSync !== null && <NextStep onGoToSync={onGoToSync} />}
        <CheckList items={items.filter((item) => item.state === "warning")} reasonOf={reasonOf} />
        <WhisparrMessages whisparrBase={whisparrBase} />
        <PassedChecks
          items={items.filter((item) => item.state === "passed")}
          when={describeInstant(view.checkedAtUtc, now)}
        />
      </ReadyCard>
    );
  }
  // The connection and webhook steps each test through their own control. Check again is offered
  // where nothing else runs the checks: in the checks step, and where no reading arrived to show a
  // step at all.
  const checkAgainInHeader = region.status === "failed" || region.status === "empty";
  const stopped =
    steps.connect === "current" &&
    steps.currentFailed &&
    registration.view?.status === "registered";

  const connected = connectedInstanceSentence(
    settings.connection.recordedVersion,
    settings.connection.address,
  );

  return (
    <SectionCard
      title={stopped ? SETUP_STOPPED : SETUP_TITLE}
      headerRight={checkAgainInHeader ? checkAgain : undefined}
    >
      {/* With no result on screen, the failed read's own sentence already says so. */}
      {hasFailed(setup.press) && view !== null && (
        <div>
          <StatusText kind="error">{SETUP_CHECK_AGAIN_FAILED}</StatusText>
        </div>
      )}
      <AsyncRegion
        state={region}
        // The connection fields stay under the sentence while a saved connection is checked again.
        reading={
          <div className="space-y-3">
            <StatusText kind="muted">{SETUP_IS_BEING_CHECKED}</StatusText>
            {connectionControls}
          </div>
        }
        outageNotice={<RefusalNotice reason={READ_IS_STALE} coveLinks />}
        content={
          <SetupSteps
            steps={steps}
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
                {connectionUnreachable(items) && <LastReachable settings={settings} now={now} />}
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
        }
        // Every answer carries the checks, so there is no empty answer to draw.
        empty={null}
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

/** Whisparr answers and no check fails. */
function ReadyCard({
  version,
  checkAgain,
  children,
}: Readonly<{ version: string | null; checkAgain: ReactNode; children: ReactNode }>) {
  return (
    <section aria-label={STATUS_TITLE}>
      <SectionCard>
        <div className="flex flex-col gap-3 sm:flex-row sm:justify-between">
          <div className="min-w-0 space-y-1 sm:flex-1">
            <div className="flex items-center gap-2">
              <HueText hue="green">
                <StateGlyph iconKey="check" className="h-5 w-5 shrink-0" />
              </HueText>
              <h3 className="text-base font-semibold text-foreground">{connectedTitle(version)}</h3>
            </div>
            {children}
          </div>
          <div className="shrink-0 self-start">{checkAgain}</div>
        </div>
      </SectionCard>
    </section>
  );
}

function NextStep({ onGoToSync }: Readonly<{ onGoToSync: () => void }>) {
  return (
    <p className="text-sm text-secondary">
      {NEXT_STEP}{" "}
      <a
        href={`#${LIBRARY_SYNC_ID}`}
        className={IN_TEXT_LINK_CLASS}
        onClick={(event) => {
          event.preventDefault();
          onGoToSync();
        }}
      >
        {NEXT_STEP_SYNC}
      </a>
      .
    </p>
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

function CheckAgain({ setup, fix }: Readonly<{ setup: UseSetupCheck; fix: UseSettingFix }>) {
  const checking = setup.press.kind === "inFlight";
  const waiting = fix.press.kind === "inFlight" ? WAITING_FOR_WHISPARR : null;
  return (
    <div className="flex items-center gap-3" aria-busy={checking}>
      <DisabledControl
        name={SETUP_CHECK_AGAIN}
        variant="ghost"
        reason={checking ? SETUP_IS_BEING_CHECKED : waiting}
        busy={checking}
        onClick={() => {
          fix.forget();
          setup.checkAgain();
        }}
      />
    </div>
  );
}

// When Whisparr last answered matters only while it does not answer. A rejected key is an answer.
const connectionUnreachable = (items: readonly SetupCheckItem[]) =>
  items.some((item) => item.kind === "connection" && item.reason === "unreachable");

const webhookMissing = (items: readonly SetupCheckItem[]) =>
  items.some((item) => item.kind === "callback" && item.reason === "notRegistered");

/**
 * The import webhook's status as last read, with the note about where the secret travels when it
 * applies. Nothing while the read runs.
 */
function RegistrationStatus({
  registration,
  now,
  size,
  sentenceShown = true,
}: Readonly<{
  registration: Registration;
  now: number;
  size?: "sm";
  /** False where another line stands in for the status sentence. */
  sentenceShown?: boolean;
}>) {
  const { view, readFailed } = registration;
  const described = view === null ? null : describeRegistration(view, now);
  const status = (
    <>
      {described !== null && sentenceShown && (
        <p>
          <StatusText kind={described.tone} size={size}>
            {described.sentence}
          </StatusText>
        </p>
      )}
      {view !== null && shouldShowLessPrivateFormNote(view) && (
        <div className="w-full">
          <RefusalNotice reason={LESS_PRIVATE_FORM_NOTE} coveLinks />
        </div>
      )}
    </>
  );
  return (
    <AsyncRegion
      state={deriveAsyncRegionState(registrationRead(view, readFailed))}
      reading={null}
      outageNotice={<RefusalNotice reason={READ_IS_STALE} coveLinks />}
      content={status}
      empty={status}
      failed={
        <p>
          <StatusText kind="error" size={size}>
            {WEBHOOK_STATUS_NOT_READ}
          </StatusText>
        </p>
      }
    />
  );
}

function LastReachable({
  settings,
  now,
}: Readonly<{ settings: WhisparrSyncSettingsView; now: number }>) {
  const { lastReachableAtUtc } = settings.connection;
  return lastReachableAtUtc === null ? null : (
    <p>
      <StatusText kind="muted">
        {lastReachableSentence(describeInstant(lastReachableAtUtc, now))}
      </StatusText>
    </p>
  );
}
