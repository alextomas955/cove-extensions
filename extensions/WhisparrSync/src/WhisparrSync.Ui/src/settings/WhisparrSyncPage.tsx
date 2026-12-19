import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { SaveBar, SectionCard, StatusText, type SaveOutcome } from "@cove-extensions/ui-shared";

import { whisparrSyncGetSettingsOptions, type WhisparrSyncSettingsView } from "../wire";
import {
  SETTINGS_ARE_BEING_READ,
  SETTINGS_COULD_NOT_BE_READ,
  SETTINGS_SAVED,
  SETTINGS_SAVE_FAILED,
  UNSAVED_CHANGES,
} from "./settingsCopy";
import { connectionBlockReason, setupBlockReason } from "../common/lib/setupLogic";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { unavailableUntilCheckPasses } from "../common/ui/copy";
import { ConnectionControls } from "./ConnectionSection";
import { FolderAgreementSection, FolderPrompts } from "./FolderAgreementSection";
import { ImportBanner } from "./ImportBanner";
import { OptionsSection } from "./OptionsSection";
import { SetupStatusSection } from "./SetupStatusSection";
import { SyncLibrarySection } from "./SyncLibrarySection";
import { WebhookForm } from "./WebhookForm";
import { stateOf } from "./folderAgreementLogic";
import { isFirstRun, unsavedFields, unsavedSummary } from "./settingsDraftLogic";
import { needsAStatedPath, setupSteps } from "./setupStatusLogic";
import { useFolderAgreement } from "./useFolderAgreement";
import { useImportBanner } from "./useImportBanner";
import { useNow } from "./useNow";
import { useRegistration } from "./useRegistration";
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

  if (query.data === undefined) {
    return (
      <SectionCard>
        {query.isError ? (
          <StatusText kind="error">{SETTINGS_COULD_NOT_BE_READ}</StatusText>
        ) : (
          <StatusText kind="muted">{SETTINGS_ARE_BEING_READ}</StatusText>
        )}
      </SectionCard>
    );
  }
  return <Settings settings={query.data} />;
}

function Settings({ settings }: Readonly<{ settings: WhisparrSyncSettingsView }>) {
  const form = useSettingsDraft(settings);
  const now = useNow();

  return (
    // The bar is fixed to the viewport and covers the foot of the page, and the host's padding
    // scale stops short of its height. The gutter is always present: one that appeared with the
    // bar would move the page under the pointer at the first edit.
    <div className="space-y-4" style={{ paddingBottom: BAR_GUTTER }}>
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
              onConnect: form.connect,
            }}
          />
          <Banner now={now} />
        </>
      ) : (
        <Connected settings={settings} form={form} now={now} />
      )}
    </div>
  );
}

function Connected({
  settings,
  form,
  now,
}: Readonly<{ settings: WhisparrSyncSettingsView; form: UseSettingsDraft; now: number }>) {
  const registration = useRegistration();
  const folders = useFolderAgreement();
  const sync = useSyncLibrary();
  const setup = useSetupCheck();
  const setupRead = { view: setup.view, failed: setup.read.failed };
  const connectionReason = connectionBlockReason(setupRead);
  const checks = setup.view?.items ?? [];
  const unsaved = unsavedFields(settings, form.draft);

  const steps = setupSteps(checks);
  // While the checks are read again the last reading decides where the connection is drawn, so a
  // save from the first step does not move the fields it was made from. Before any reading they
  // are in the options card.
  const failing = setup.view === null ? null : steps.connect === "current";
  const [heldFailing, setHeldFailing] = useState(false);
  if (failing !== null && failing !== heldFailing) setHeldFailing(failing);
  const connecting = failing ?? heldFailing;
  const registers = steps.webhook === "current";
  const webhookForm = (
    <WebhookForm
      registration={registration}
      connectionReason={connectionReason}
      collapsed={registers}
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
      ? lines.filter((line) => stateOf(line) === "needsAPath")
      : [];

  return (
    <>
      <SetupStatusSection
        setup={setup}
        settings={settings}
        now={now}
        registration={{ view: registration.view, readFailed: registration.readFailed }}
        connectionControls={connecting ? connectionControls : null}
        testAnswered={form.test.phase === "answered"}
        webhookForm={registers ? webhookForm : null}
        folderPrompts={
          asked.length === 0 ? null : <FolderPrompts folders={folders} lines={asked} />
        }
      />

      <Banner now={now} />

      {connecting ? null : (
        <SyncLibrarySection
          counts={sync.read?.view ?? null}
          preview={deriveAsyncRegionState(sync.preview)}
          counting={sync.counting}
          recountFailed={sync.recountFailed}
          now={now}
          onCount={sync.count}
          setupReason={setupBlockReason(setupRead, unavailableUntilCheckPasses)}
          connectionReason={connectionReason}
          syncRunning={sync.syncRunning}
          runFailed={sync.runFailed}
          lastSyncedAt={sync.read?.lastSyncedAt ?? null}
          starting={sync.starting}
          refused={sync.refused}
          monitorAlso={sync.monitorAlso}
          onMonitorAlso={sync.chooseMonitorAlso}
          onSync={sync.sync}
        />
      )}

      <OptionsSection
        connectionAddress={settings.connection.address}
        connectionControls={connecting ? null : connectionControls}
        webhookAddress={registration.view?.registeredAddress ?? ""}
        webhookForm={registers ? null : webhookForm}
        folders={
          // The folder read asks Whisparr, so it has nothing to show while the connection fails.
          connecting ? null : (
            <FolderAgreementSection
              folders={folders}
              lines={lines.filter((line) => !asked.includes(line))}
            />
          )
        }
        storedBehavior={settings.upgradeBehavior}
        storedLinkAfterScan={settings.linkAfterScan}
        behavior={form.draft.upgradeBehavior}
        onBehaviorChange={form.editBehavior}
        linkAfterScan={form.draft.linkAfterScan}
        onLinkAfterScan={form.editLinkAfterScan}
      />

      <SaveBar
        dirty={unsaved.length > 0}
        saving={form.save.status === "saving"}
        canSave
        summary={
          <>
            <div className="text-sm font-semibold text-foreground">{UNSAVED_CHANGES}</div>
            <div className="mt-0.5 text-xs text-secondary">{unsavedSummary(unsaved)}</div>
          </>
        }
        outcome={saveOutcome(form.save)}
        onSave={form.saveDraft}
        onDiscard={form.discard}
      />
    </>
  );
}

function Banner({ now }: Readonly<{ now: number }>) {
  const banner = useImportBanner();
  return (
    <ImportBanner
      read={banner.read}
      view={banner.view}
      now={now}
      onDismiss={banner.dismiss}
      dismissing={banner.dismissing}
      onRetry={banner.retry}
      retrying={banner.retrying}
      notTakenAgain={banner.notTakenAgain}
    />
  );
}

// The bar, including the wrapper that holds it off the foot of the viewport.
const BAR_GUTTER = "96px";

function saveOutcome(save: SaveState): SaveOutcome {
  if (save.status === "failed") {
    return { kind: "failed", message: SETTINGS_SAVE_FAILED };
  }
  return save.status === "saved" ? { kind: "saved", message: SETTINGS_SAVED } : { kind: "none" };
}
