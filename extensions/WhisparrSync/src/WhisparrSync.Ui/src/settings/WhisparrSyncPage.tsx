import { SaveBar, type SaveOutcome } from "@cove-extensions/ui-shared";

import {
  CONNECTION_IS_STILL_BEING_READ,
  NOTHING_CAN_ACT_ON_AN_UNREAD_CONNECTION,
  SETTINGS_SAVED,
  settingsSaveFailedSentence,
  UNSAVED_CHANGES,
} from "./settingsCopy";
import { connectionBlockReason, setupBlockReason } from "../common/lib/setupLogic";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { ConnectionSection } from "./ConnectionSection";
import { FolderAgreementSection } from "./FolderAgreementSection";
import { ImportBanner } from "./ImportBanner";
import { ImportBehaviorSection } from "./ImportBehaviorSection";
import { ImportWebhookSection } from "./ImportWebhookSection";
import { SetupChecklistSection } from "./SetupChecklistSection";
import { SyncLibrarySection } from "./SyncLibrarySection";
import { WhisparrHealthSection } from "./WhisparrHealthSection";
import { useNow } from "./useNow";
import { testsStoredConnection, unsavedFields, unsavedSummary } from "./settingsDraftLogic";
import { useSettingsDraft, type SaveState } from "./useSettingsDraft";
import { useImportBanner } from "./useImportBanner";
import { useSyncLibrary } from "./useSyncLibrary";
import { useRegistration } from "./useRegistration";
import { useSetupCheck } from "./useSetupCheck";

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
  const settings = useSettingsDraft();
  const registration = useRegistration();
  const banner = useImportBanner();
  const sync = useSyncLibrary();
  const unsaved = unsavedFields(settings.settings, settings.draft);
  const now = useNow();
  const setup = useSetupCheck();
  const setupRead = { view: setup.view, failed: setup.read.failed };

  // One reason stated once, rather than the same sentence beside each control that shares it.
  const sharedReason =
    settings.settings === null ? reasonNothingIsReadable(settings.readFailed) : null;

  return (
    // The bar is fixed to the viewport and covers the foot of the page, and the host's padding
    // scale stops short of its height. The gutter is always present: one that appeared with the
    // bar would move the page under the pointer at the first edit.
    <div className="space-y-4" style={{ paddingBottom: BAR_GUTTER }}>
      <SetupChecklistSection setup={setup} />

      <WhisparrHealthSection />

      <ImportBanner
        read={banner.read}
        view={banner.view}
        now={now}
        onDismiss={banner.dismiss}
        dismissing={banner.dismissing}
        onRetry={banner.retry}
        retrying={banner.retrying}
        refusedAgain={banner.refusedAgain}
      />

      <FolderAgreementSection />

      {sharedReason === null ? null : (
        <RefusalNotice reason={sharedReason} affectedControls={SHARED_REASON_CONTROLS} />
      )}

      <ConnectionSection
        settings={settings.settings}
        readFailed={settings.readFailed}
        draft={settings.draft}
        test={settings.test}
        testsStored={testsStoredConnection(settings.settings, settings.draft)}
        sharedReason={sharedReason}
        now={now}
        onAddressChange={settings.editAddress}
        onKeyChange={settings.editKey}
        onClearStoredKey={settings.clearStoredKey}
        onWebAddressChange={settings.editWebAddress}
        onTest={settings.runTest}
      />

      <ImportWebhookSection
        view={registration.view}
        readFailed={registration.readFailed}
        address={registration.address}
        registering={registration.registering}
        registerError={registration.registerError}
        copyResult={registration.copyResult}
        now={now}
        sharedReason={sharedReason}
        connectionReason={connectionBlockReason(setupRead)}
        onAddressChange={registration.editAddress}
        onCopy={registration.copy}
        onCopySecret={registration.copySecret}
        onRegister={registration.register}
      />

      <ImportBehaviorSection
        behavior={settings.draft.upgradeBehavior}
        sharedReason={sharedReason}
        onChange={settings.editBehavior}
      />

      <SyncLibrarySection
        counts={sync.read?.view ?? null}
        preview={deriveAsyncRegionState(sync.preview)}
        counting={sync.counting}
        recountFailed={sync.recountFailed}
        now={now}
        onCount={sync.count}
        setupReason={setupBlockReason(setupRead)}
        sharedReason={sharedReason}
        connectionReason={connectionBlockReason(setupRead)}
        syncRunning={sync.syncRunning}
        lastSyncedAt={sync.read?.lastSyncedAt ?? null}
        starting={sync.starting}
        started={sync.started}
        refused={sync.refused}
        monitorAlso={sync.monitorAlso}
        onMonitorAlso={sync.chooseMonitorAlso}
        onSync={sync.sync}
        linkAfterScan={settings.draft.linkAfterScan}
        onLinkAfterScan={settings.editLinkAfterScan}
      />

      <SaveBar
        dirty={unsaved.length > 0}
        saving={settings.save.status === "saving"}
        canSave={settings.settings !== null}
        summary={
          <>
            <div className="text-sm font-semibold text-foreground">{UNSAVED_CHANGES}</div>
            <div className="mt-0.5 text-xs text-secondary">{unsavedSummary(unsaved)}</div>
          </>
        }
        outcome={saveOutcome(settings.save)}
        onSave={settings.saveDraft}
        onDiscard={settings.discard}
      />
    </div>
  );
}

// The bar, including the wrapper that holds it off the foot of the viewport.
const BAR_GUTTER = "96px";

function saveOutcome(save: SaveState): SaveOutcome {
  if (save.status === "failed") {
    return { kind: "failed", message: settingsSaveFailedSentence(save.message) };
  }
  return save.status === "saved" ? { kind: "saved", message: SETTINGS_SAVED } : { kind: "none" };
}

// The connection test, the callback registration, the replacement-file choice, the library sync
// and the choice to link what each scan adds.
// The bar's save control is not among them: nothing can be unsaved before the settings have
// arrived, so the bar is not drawn while the reason stands. Nor are the key controls, which are
// drawn only for a stored key the same unread settings withhold.
const SHARED_REASON_CONTROLS = 5;

function reasonNothingIsReadable(readFailed: boolean): string {
  return readFailed ? NOTHING_CAN_ACT_ON_AN_UNREAD_CONNECTION : CONNECTION_IS_STILL_BEING_READ;
}
