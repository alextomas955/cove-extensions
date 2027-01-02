import { useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  Button,
  HELPER_CLASS,
  SaveBar,
  SectionCard,
  Spinner,
  StatusText,
  SUBTITLE_CLASS,
  type SaveOutcome,
} from "@cove-extensions/ui-shared";

import { whisparrSyncGetSettingsOptions, type WhisparrSyncSettingsView } from "../wire";
import {
  CONNECT_ROW_TITLE,
  CONNECT_TITLE,
  QUALITY_PROFILE_NOT_SAVED,
  SETTINGS_ARE_BEING_READ,
  SETTINGS_COULD_NOT_BE_READ,
  SETTINGS_SAVED,
  SETTINGS_SAVE_FAILED,
  UNSAVED_CHANGES,
  WEBHOOK_SECTION_TITLE,
  SETUP_TITLE,
} from "./settingsCopy";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { asyncReadOf, deriveAsyncRegionState } from "../common/ui/asyncRead";
import { STUCK_DOWNLOADS_VIEW, TRY_AGAIN } from "../common/ui/copy";
import { useStuckDownloadCount } from "../common/lib/useStuckDownloadCount";
import { CoveLinksContext } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { ConnectionRow } from "./connection/ConnectionRow";
import { openInWhisparrFails } from "./connection/connectionCopy";
import { ConnectForm, ConnectionControls } from "./connection/ConnectionForms";
import { FolderPrompts } from "./library-paths/FolderAgreementSection";
import { PauseCard } from "./pausing/PauseCard";
import { useDownloadsPause, type UseDownloadsPause } from "./pausing/useDownloadsPause";
import { ImportBanner } from "./import-banner/ImportBanner";
import { LibraryPathsRow } from "./library-paths/LibraryPathsRow";
import { RenamingNotice } from "./renaming/RenamingNotice";
import { SettingsCard } from "./SettingsCard";
import { LIBRARY_SYNC_ID, SetupStatusCard } from "./setup/SetupStatusCard";
import { SetupSteps } from "./setup/SetupSteps";
import { StuckDownloadsView } from "./stuck-downloads/StuckDownloadsView";
import { SyncLibrarySection } from "./syncing/SyncLibrarySection";
import { useSettingsView } from "./stuck-downloads/settingsView";
import { StuckDownloadsBar } from "./stuck-downloads/StuckDownloadsBar";
import { WebhookForm } from "./webhook/WebhookForm";
import { addressOnPageHost, whisparrBase } from "./address";
import { hasFailed } from "./changeFailure";
import { needOf } from "./library-paths/folderAgreement";
import { isFirstRun, saveUnavailability, unsavedFields, unsavedSummary } from "./settingsDraft";
import {
  connectionBlockReason,
  needsAStatedPath,
  offersCheckAgain,
  setupBlockReason,
  setupSteps,
} from "./setup/setupStatus";
import { useFolderAgreement } from "./library-paths/useFolderAgreement";
import { useNow } from "./useNow";
import { useQualityProfile } from "./useQualityProfile";
import { useRegistration, type UseRegistration } from "./webhook/useRegistration";
import { useSettingsDraft, type UseSettingsDraft } from "./useSettingsDraft";
import { useSetupCheck } from "./setup/useSetupCheck";
import { useSyncLibrary } from "./syncing/useSyncLibrary";

/**
 * Cove draws the tab header from the manifest, so a page heading here would show the name twice.
 */
export function WhisparrSyncPage() {
  const query = useQuery(whisparrSyncGetSettingsOptions());

  return (
    <AsyncRegion
      state={deriveAsyncRegionState(asyncReadOf(query))}
      reading={
        <SectionCard>
          <div className="flex items-center gap-3">
            <Spinner />
            <StatusText kind="muted">{SETTINGS_ARE_BEING_READ}</StatusText>
          </div>
        </SectionCard>
      }
      content={
        query.data === undefined ? null : (
          <CoveLinksContext value={true}>
            <Settings settings={query.data} />
          </CoveLinksContext>
        )
      }
      failed={
        <SectionCard>
          <div className="flex flex-wrap items-center gap-3">
            <p role="alert">
              <StatusText kind="error" size="sm">
                {SETTINGS_COULD_NOT_BE_READ}
              </StatusText>
            </p>
            <Button
              variant="ghost"
              onClick={() => {
                void query.refetch();
              }}
            >
              {TRY_AGAIN}
            </Button>
          </div>
        </SectionCard>
      }
    />
  );
}

function Settings({ settings }: Readonly<{ settings: WhisparrSyncSettingsView }>) {
  const form = useSettingsDraft(settings);
  const registration = useRegistration();
  const downloads = useDownloadsPause();
  const now = useNow();
  const { view } = registration;
  const base = whisparrBase(settings);
  // The key can be cleared during a pause.
  const pauseIsHeld = downloads.view !== null && downloads.view.pausedAtUtc !== null;
  const shown = useSettingsView();

  if (shown === STUCK_DOWNLOADS_VIEW && !isFirstRun(settings)) {
    return (
      <div className="space-y-4">
        <StuckDownloadsView whisparrBase={base} />
      </div>
    );
  }

  return (
    <div className="space-y-4">
      {isFirstRun(settings) ? (
        <>
          <SectionCard title={SETUP_TITLE}>
            <SetupSteps
              steps={setupSteps([])}
              connect={
                <ConnectForm
                  settings={settings}
                  form={form}
                  signInNote={view !== null && !view.registrationIsSafe}
                  pauseIsHeld={pauseIsHeld}
                  // A first Connect also registers the webhook. It does not where the status was
                  // not read, because then no sign-in note was shown.
                  onConnect={() =>
                    form.connect(() => {
                      if (view !== null) registration.connect();
                    })
                  }
                />
              }
            />
          </SectionCard>
          {pauseIsHeld && <PauseCard downloads={downloads} whisparrBase={base} />}
          <ImportBanner whisparrBase={base} />
        </>
      ) : (
        <Connected
          settings={settings}
          whisparrBase={base}
          form={form}
          registration={registration}
          downloads={downloads}
          pauseIsHeld={pauseIsHeld}
          now={now}
        />
      )}
    </div>
  );
}

function Connected({
  settings,
  whisparrBase,
  form,
  registration,
  downloads,
  pauseIsHeld,
  now,
}: Readonly<{
  settings: WhisparrSyncSettingsView;
  whisparrBase: string;
  form: UseSettingsDraft;
  registration: UseRegistration;
  downloads: UseDownloadsPause;
  pauseIsHeld: boolean;
  now: number;
}>) {
  const stuck = useStuckDownloadCount();
  const folders = useFolderAgreement();
  const sync = useSyncLibrary();
  const setup = useSetupCheck();
  const connectionReason = connectionBlockReason(setup.state);
  const checks = setup.view?.items ?? [];
  const unsaved = unsavedFields(settings, form.draft);
  const saveReason = saveUnavailability(settings, form.draft);

  const steps = setupSteps(checks);
  // The last reading decides while the checks run again, so a save from the first step does not
  // move the fields it was made from.
  const failing = setup.view === null ? null : steps.connect === "current";
  const [heldFailing, setHeldFailing] = useState(false);
  if (failing !== null && failing !== heldFailing) setHeldFailing(failing);
  const connecting = failing ?? heldFailing;
  const registers = steps.webhook === "current";
  const webhookForm = (
    <WebhookForm
      registration={registration}
      connectionReason={connectionReason}
      mode={registers ? "setup" : "connection"}
      whisparrBase={whisparrBase}
    />
  );

  const connectionControls = (
    <ConnectionControls settings={settings} form={form} pauseIsHeld={pauseIsHeld} />
  );

  const lines = folders.view?.roots ?? [];
  const asked =
    steps.checks === "current" && needsAStatedPath(checks)
      ? lines.filter((line) => line.state === "needsPath")
      : [];
  const checkAgainOffered = offersCheckAgain(
    deriveAsyncRegionState(setup.read),
    checks,
    setup.state.kind === "notPermitted",
  );

  const qualityProfile = useQualityProfile(settings, form, checkAgainOffered);

  // Null until a folder needs something here or a press decides it. After that only a press does.
  const [pathsShown, setPathsShown] = useState<boolean | null>(null);
  const askedIsKnown = setup.view !== null || setup.read.failed;
  const showsAFolder = lines.some(
    (line) =>
      !asked.includes(line) && (needOf(line) !== null || folders.answers[line.root] !== undefined),
  );
  if (pathsShown === null && askedIsKnown && showsAFolder) setPathsShown(true);

  const { address } = settings.connection;
  const syncCard = useRef<HTMLDivElement>(null);
  const neverSynced = sync.lastSyncedAt === null && !sync.syncRunning;
  const coveAddress = registration.view?.coveAddress ?? "";

  return (
    <>
      {stuck !== null && <StuckDownloadsBar count={stuck} />}

      <RenamingNotice
        renaming={setup.view?.renaming ?? null}
        connectionReason={connectionReason}
        whisparrBase={whisparrBase}
      />

      <ImportBanner whisparrBase={whisparrBase} />

      <SetupStatusCard
        setup={setup}
        steps={steps}
        settings={settings}
        whisparrBase={whisparrBase}
        now={now}
        registration={registration}
        connectionControls={connecting ? connectionControls : null}
        testStatesTheFailure={
          form.testPress.kind === "answered" &&
          form.testPress.answer.kind === checks.find((item) => item.kind === "connection")?.reason
        }
        webhookForm={registers ? webhookForm : null}
        folderPrompts={
          asked.length === 0 ? null : (
            <FolderPrompts folders={folders} lines={asked} checkAgainOffered={checkAgainOffered} />
          )
        }
        onGoToSync={neverSynced ? () => syncCard.current?.focus() : null}
      />

      <SettingsCard
        qualityProfile={qualityProfile}
        whisparrBase={whisparrBase}
        source={setup.view?.source ?? null}
        form={form}
      />

      {!connecting && (
        <SectionCard title={CONNECT_TITLE}>
          <div>
            {/* The save bar names an edit of the connection, so its row closes over one. */}
            <ConnectionRow
              name={CONNECT_ROW_TITLE}
              value={address}
              note={unopenableAddressNote(address, form.draft.webAddress)}
            >
              {connectionControls}
            </ConnectionRow>
            {!registers && (
              <ConnectionRow
                name={WEBHOOK_SECTION_TITLE}
                value={coveAddress}
                edited={registration.address !== null && registration.address !== coveAddress}
                onDiscard={registration.discardAddress}
              >
                {webhookForm}
              </ConnectionRow>
            )}
            <LibraryPathsRow
              folders={folders}
              asked={asked}
              checkAgainOffered={checkAgainOffered}
              open={pathsShown ?? false}
              onOpen={setPathsShown}
            />
          </div>
        </SectionCard>
      )}

      {(!connecting || pauseIsHeld) && (
        <PauseCard downloads={downloads} whisparrBase={whisparrBase} />
      )}

      {!connecting && (
        <div ref={syncCard} id={LIBRARY_SYNC_ID} tabIndex={-1} className="outline-none">
          <SyncLibrarySection
            sync={sync}
            now={now}
            deletedFileBehavior={settings.deletedFileBehavior}
            setupReason={setupBlockReason(setup.state)}
            connectionReason={connectionReason}
          />
        </div>
      )}

      <SaveBar
        dirty={unsaved.length > 0}
        saving={form.savePress.kind === "inFlight"}
        canSave={saveReason === null}
        summary={
          <>
            <div className={SUBTITLE_CLASS}>{UNSAVED_CHANGES}</div>
            <div className={`mt-0.5 ${HELPER_CLASS}`}>{saveReason ?? unsavedSummary(unsaved)}</div>
          </>
        }
        outcome={saveOutcome(form.savePress)}
        onSave={form.save}
        onDiscard={form.discard}
      />
    </>
  );
}

function saveOutcome(save: UseSettingsDraft["savePress"]): SaveOutcome {
  if (hasFailed(save)) return { kind: "failed", message: SETTINGS_SAVE_FAILED };
  if (save.kind !== "answered") return { kind: "none" };
  return save.answer.qualityProfileRefused
    ? { kind: "partlySaved", message: QUALITY_PROFILE_NOT_SAVED }
    : { kind: "saved", message: SETTINGS_SAVED };
}

/** Undefined where a browser can open Whisparr at the address the links use. */
function unopenableAddressNote(address: string, webAddress: string) {
  if (webAddress.trim() !== "") return undefined;
  const openable = addressOnPageHost(address, window.location.hostname);
  return openable === null ? undefined : (
    <RefusalNotice reason={openInWhisparrFails(address, openable)} />
  );
}
