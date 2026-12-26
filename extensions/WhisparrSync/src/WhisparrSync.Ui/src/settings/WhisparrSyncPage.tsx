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
} from "./settingsCopy";
import { connectionBlockReason, setupBlockReason } from "../common/lib/setupLogic";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { asyncReadOf, deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { SETUP_COULD_NOT_BE_READ, TRY_AGAIN, unavailableUntilCheckPasses } from "../common/ui/copy";
import { ConnectionRow } from "./ConnectionRow";
import { ConnectionControls } from "./ConnectionSection";
import { FolderPrompts } from "./FolderAgreementSection";
import { ImportBanner } from "./ImportBanner";
import { LibraryPathsRow } from "./LibraryPathsRow";
import { RenamingNotice } from "./RenamingNotice";
import { SettingsCard } from "./SettingsCard";
import { LIBRARY_SYNC_ID, SetupStatusSection } from "./SetupStatusSection";
import { SyncLibrarySection } from "./SyncLibrarySection";
import { WebhookForm } from "./WebhookForm";
import { needOf } from "./folderAgreementLogic";
import {
  isFirstRun,
  saveUnavailability,
  unsavedFields,
  unsavedSummary,
} from "./settingsDraftLogic";
import { needsAStatedPath, offersCheckAgain, setupSteps, whisparrBase } from "./setupStatusLogic";
import { useFolderAgreement } from "./useFolderAgreement";
import { useImportBanner } from "./useImportBanner";
import { useNow } from "./useNow";
import { useQualityProfile } from "./useQualityProfile";
import { useRegistration, type UseRegistration } from "./useRegistration";
import { useSettingsDraft, type SaveState, type UseSettingsDraft } from "./useSettingsDraft";
import { useSetupCheck } from "./useSetupCheck";
import { useSyncLibrary } from "./useSyncLibrary";

/**
 * The component the host mounts inside the "Whisparr Sync" settings tab.
 *
 * The host draws the tab header from the manifest and adds no card chrome. This component must add
 * no outer page heading and no page gutter, or the tab name is drawn twice.
 *
 * The host passes `{ onNavigate }`; this surface does not navigate and ignores it. Styling is host
 * Tailwind token classes only, because the host's Tailwind JIT never scans this bundle.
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
      content={query.data === undefined ? null : <Settings settings={query.data} />}
      // Every answer carries the settings, so there is no empty answer to draw.
      empty={null}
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
  const now = useNow();
  const { view } = registration;

  return (
    <div className="space-y-4">
      {isFirstRun(settings) ? (
        <>
          <SetupStatusSection
            connect={{
              settings,
              draft: form.draft,
              test: form.test,
              save: form.save,
              onAddressChange: form.editAddress,
              onKeyChange: form.editKey,
              onWebAddressChange: form.editWebAddress,
              signInNote: view !== null && !view.registrationIsSafe,
              // A first Connect also registers the webhook, so setup asks for one press. It does
              // not where the status was not read, because then no sign-in note was shown.
              onConnect: () => {
                form.connect(() => {
                  if (view !== null) registration.connect();
                });
              },
            }}
          />
          <Banner settings={settings} />
        </>
      ) : (
        <Connected settings={settings} form={form} registration={registration} now={now} />
      )}
    </div>
  );
}

function Connected({
  settings,
  form,
  registration,
  now,
}: Readonly<{
  settings: WhisparrSyncSettingsView;
  form: UseSettingsDraft;
  registration: UseRegistration;
  now: number;
}>) {
  const folders = useFolderAgreement();
  const sync = useSyncLibrary();
  const setup = useSetupCheck();
  const setupRead = { view: setup.view, failed: setup.read.failed, refused: setup.refused };
  const connectionReason = connectionBlockReason(setupRead);
  const checks = setup.view?.items ?? [];
  const unsaved = unsavedFields(settings, form.draft);
  const saveReason = saveUnavailability(settings, form.draft);

  const steps = setupSteps(checks);
  // While the checks are read again the last reading decides where the connection is drawn, so a
  // save from the first step does not move the fields it was made from. Before any reading they
  // are in the connection card.
  const failing = setup.view === null ? null : steps.connect === "current";
  const [heldFailing, setHeldFailing] = useState(false);
  if (failing !== null && failing !== heldFailing) setHeldFailing(failing);
  const connecting = failing ?? heldFailing;
  const registers = steps.webhook === "current";
  const openWhisparrAt = whisparrBase(settings.webAddress, settings.connection.address);
  const webhookForm = (
    <WebhookForm
      registration={registration}
      connectionReason={connectionReason}
      mode={registers ? "setup" : "connection"}
      whisparrBase={openWhisparrAt}
    />
  );

  const connectionControls = (
    <ConnectionControls
      settings={settings}
      draft={form.draft}
      test={form.test}
      onAddressChange={form.editAddress}
      onKeyChange={form.editKey}
      onClearStoredKey={form.clearStoredKey}
      onWebAddressChange={form.editWebAddress}
      onTest={form.runTest}
    />
  );

  const lines = folders.view?.roots ?? [];
  const asked =
    steps.checks === "current" && needsAStatedPath(checks)
      ? lines.filter((line) => line.state === "needsPath")
      : [];
  const checkAgainOffered = offersCheckAgain(
    deriveAsyncRegionState(setup.read),
    checks,
    setup.refused,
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

  const syncCard = useRef<HTMLDivElement>(null);
  const neverSynced = sync.read?.lastSyncedAt === null && !sync.syncRunning;
  const coveAddress = registration.view?.coveAddress ?? "";

  return (
    <>
      <RenamingNotice
        renaming={setup.view?.renaming ?? null}
        connectionReason={connectionReason}
        whisparrBase={openWhisparrAt}
      />

      <Banner settings={settings} />

      <SetupStatusSection
        setup={setup}
        settings={settings}
        now={now}
        registration={{ view: registration.view, readFailed: registration.readFailed }}
        connectionControls={connecting ? connectionControls : null}
        testAnswered={form.test.phase === "answered"}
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
        whisparrBase={openWhisparrAt}
        behavior={form.draft.upgradeBehavior}
        onBehaviorChange={form.editBehavior}
        linkAfterScan={form.draft.linkAfterScan}
        onLinkAfterScan={form.editLinkAfterScan}
        performers={form.draft.performersInWhisparr}
        onPerformersChange={form.editPerformers}
      />

      {/* While the connection fails, its form is in the setup card and nothing below can act. */}
      {!connecting && (
        <>
          <SectionCard title={CONNECT_TITLE}>
            <div>
              {/* The save bar names an edit of the connection, so its row closes over one. */}
              <ConnectionRow name={CONNECT_ROW_TITLE} value={settings.connection.address}>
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

          <div ref={syncCard} id={LIBRARY_SYNC_ID} tabIndex={-1} className="outline-none">
            <SyncLibrarySection
              counts={sync.counts}
              preview={deriveAsyncRegionState(sync.preview)}
              counting={sync.counting}
              recountFailed={sync.recountFailed}
              now={now}
              onCount={sync.count}
              setupReason={setupBlockReason(
                setupRead,
                unavailableUntilCheckPasses,
                SETUP_COULD_NOT_BE_READ,
              )}
              connectionReason={connectionReason}
              syncRunning={sync.syncRunning}
              runResult={sync.runResult}
              lastSyncedAt={sync.read?.lastSyncedAt}
              starting={sync.starting}
              refused={sync.refused}
              monitorAlso={sync.monitorAlso}
              onMonitorAlso={sync.chooseMonitorAlso}
              onSync={sync.sync}
            />
          </div>
        </>
      )}

      <SaveBar
        dirty={unsaved.length > 0}
        saving={form.save.status === "saving"}
        canSave={saveReason === null}
        summary={
          <>
            <div className={SUBTITLE_CLASS}>{UNSAVED_CHANGES}</div>
            <div className={`mt-0.5 ${HELPER_CLASS}`}>{saveReason ?? unsavedSummary(unsaved)}</div>
          </>
        }
        outcome={saveOutcome(form.save)}
        onSave={form.saveDraft}
        onDiscard={form.discard}
      />
    </>
  );
}

function Banner({ settings }: Readonly<{ settings: WhisparrSyncSettingsView }>) {
  const banner = useImportBanner();
  return (
    <ImportBanner
      read={banner.read}
      view={banner.view}
      whisparrBase={whisparrBase(settings.webAddress, settings.connection.address)}
      onReread={banner.reread}
      onDismiss={banner.dismiss}
      dismissing={banner.dismissing}
      dismissFailed={banner.dismissFailed}
      onRetry={banner.retry}
      retrying={banner.retrying}
      retryFailed={banner.retryFailed}
      notTakenAgain={banner.notTakenAgain}
      takenIn={banner.takenIn}
      noLongerListed={banner.noLongerListed}
    />
  );
}

function saveOutcome(save: SaveState): SaveOutcome {
  if (save.status === "failed") {
    return { kind: "failed", message: SETTINGS_SAVE_FAILED };
  }
  if (save.status === "partlySaved") {
    return { kind: "partlySaved", message: QUALITY_PROFILE_NOT_SAVED };
  }
  return save.status === "saved" ? { kind: "saved", message: SETTINGS_SAVED } : { kind: "none" };
}
