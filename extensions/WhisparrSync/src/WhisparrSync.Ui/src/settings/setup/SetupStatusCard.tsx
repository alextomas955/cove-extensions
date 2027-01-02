/** Shows the numbered steps until the setup is ready, and its status from then on. */
import type { ReactNode } from "react";
import { HueText, SectionCard, StatusText } from "@cove-extensions/ui-shared";

import type { SetupCheckItem, SetupCheckKind, WhisparrSyncSettingsView } from "../../wire";
import { AsyncRegion } from "../../common/ui/AsyncRegion";
import { DisabledControl } from "../../common/ui/DisabledControl";
import { MarkedLine } from "../../common/ui/MarkedLine";
import { OutcomeLine } from "../../common/ui/OutcomeLine";
import { IN_TEXT_LINK_CLASS, InAppLink } from "../../common/ui/PlaceSentence";
import { RefusalNotice } from "../../common/ui/RefusalNotice";
import { StateGlyph } from "../../common/ui/StateGlyph";
import { deriveAsyncRegionState } from "../../common/ui/asyncRead";
import {
  counted,
  READ_IS_STALE,
  SETUP_IS_BEING_CHECKED,
  WAITING_FOR_WHISPARR,
} from "../../common/ui/copy";
import {
  SETUP_CHECK_AGAIN,
  SETUP_CHECK_AGAIN_FAILED,
  SETUP_COULD_NOT_BE_READ,
  SETUP_STOPPED,
  connectedInstanceSentence,
  lastReachableSentence,
  NEXT_STEP,
  NEXT_STEP_SYNC,
  STATUS_TITLE,
} from "./setupCopy";
import {
  LINK_IN_QUESTION,
  SETUP_TITLE,
  connectedTitle,
  webhookReachedSentence,
} from "../settingsCopy";
import { hasFailed } from "../changeFailure";
import { QUESTIONED_LINKS_HREF, useQuestionedLinkCount } from "../useQuestionedLinkCount";
import { describeInstant } from "../relativeTime";
import { SettingFix } from "./SettingFix";
import { CheckList, PassedChecks, Reason } from "./SetupChecks";
import { SetupSteps } from "./SetupSteps";
import { fixableSetting, fixOutcome } from "./fixOutcome";
import { isDrawnAsFailed, type SetupProgress } from "./setupStatus";
import type { UseSetupCheck } from "./useSetupCheck";
import { useSettingFix, type UseSettingFix } from "./useSettingFix";
import { WhisparrMessages } from "./WhisparrMessages";
import { useKeptFocus } from "../useKeptFocus";
import { type Registration, RegistrationStatus } from "../webhook/RegistrationStatus";

interface SetupStatusCardProps {
  setup: UseSetupCheck;
  steps: SetupProgress;
  settings: WhisparrSyncSettingsView;
  whisparrBase: string;
  now: number;
  registration: Registration;
  /** Drawn in the connection step. */
  connectionControls: ReactNode;
  testStatesTheFailure: boolean;
  /** Drawn in the webhook step. */
  webhookForm: ReactNode;
  /** Drawn in the checks step while a root folder check asks for a path. */
  folderPrompts: ReactNode;
  /** Null once a sync has run. */
  onGoToSync: (() => void) | null;
}

// The outcome is said here once the check it is about is gone, and in the check until then.
export function SetupStatusCard(props: Readonly<SetupStatusCardProps>) {
  const { view } = props.setup;
  const fix = useSettingFix(props.settings.connection.address);
  const outcome = fixOutcome(fix.press, view?.items ?? []);
  const said = outcome === null || outcome.stillFails ? null : outcome;
  const line = useKeptFocus(said !== null, said !== null);
  return (
    <div>
      <Card {...props} fix={fix} />
      <div ref={line} tabIndex={-1} className="outline-none">
        <OutcomeLine
          outcome={said}
          whisparrBase={props.whisparrBase}
          className={said === null ? undefined : "mt-2"}
        />
      </div>
    </div>
  );
}

export const LIBRARY_SYNC_ID = "whisparr-library-sync";

function Card({
  setup,
  steps,
  settings,
  whisparrBase,
  now,
  registration,
  connectionControls,
  testStatesTheFailure,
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
  // The stored version is from the last connection test, and Whisparr may have been updated since.
  const version = view?.version ?? settings.connection.recordedVersion;
  const region = deriveAsyncRegionState(setup.read);
  const checkAgain = <CheckAgain setup={setup} fix={fix} />;
  const reasonOf = (item: SetupCheckItem, lead = false) => {
    const setting = fixableSetting(item);
    return setting === null ? (
      <Reason
        item={item}
        address={settings.connection.address}
        source={view?.source ?? null}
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
    const warnings = items.filter((item) => item.state === "warning");
    // A hint and not a fault, so it stands below what needs the user.
    const isHint = (item: SetupCheckItem) => item.reason === "titleSearchOff";
    return (
      <ReadyCard version={version} checkAgain={checkAgain}>
        {hasFailed(setup.press) && (
          <p role="alert">
            <MarkedLine mark="problem" sentence={SETUP_CHECK_AGAIN_FAILED} size="sm" />
          </p>
        )}
        {region.outage && <RefusalNotice reason={READ_IS_STALE} />}
        <CheckList items={warnings.filter((item) => !isHint(item))} reasonOf={reasonOf} />
        {onGoToSync !== null && <NextStep onGoToSync={onGoToSync} />}
        <QuestionedLinks />
        <WhisparrMessages whisparrBase={whisparrBase} />
        <RegistrationStatus
          registration={registration}
          now={now}
          size="sm"
          // The next step says more than that no import arrived.
          sentenceShown={onGoToSync === null || !noImportYet}
        />
        <CheckList items={warnings.filter(isHint)} reasonOf={reasonOf} />
        <PassedChecks
          items={items.filter((item) => item.state === "passed")}
          when={describeInstant(view.checkedAtUtc, now)}
        />
      </ReadyCard>
    );
  }
  const stopped =
    steps.connect === "current" &&
    steps.currentFailed &&
    registration.view?.status === "registered";

  const connected = connectedInstanceSentence(version, settings.connection.address);

  return (
    <SectionCard
      title={stopped ? SETUP_STOPPED : SETUP_TITLE}
      // The connection and webhook steps each test through their own control, so Check again is
      // offered only in the checks step and where no reading arrived.
      headerRight={region.status === "failed" ? checkAgain : undefined}
    >
      {/* With no result on screen, the failed read's own sentence already says so. */}
      {hasFailed(setup.press) && view !== null && (
        <p role="alert">
          <MarkedLine mark="problem" sentence={SETUP_CHECK_AGAIN_FAILED} />
        </p>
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
        outageNotice={<RefusalNotice reason={READ_IS_STALE} />}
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
              connect: testStatesTheFailure ? null : leadOf("connection"),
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

function QuestionedLinks() {
  const count = useQuestionedLinkCount();
  return count === 0 ? null : (
    <p>
      <StatusText kind="muted" size="sm">
        {LINK_IN_QUESTION}:{" "}
        <InAppLink href={QUESTIONED_LINKS_HREF}>{counted(count, "video")}</InAppLink>.
      </StatusText>
    </p>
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
