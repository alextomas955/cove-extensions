/** Cove gives this tab the whole page, with no card around it. */
import { useCallback, useRef, useState, type ReactNode } from "react";

import { Button, SaveBar, StatusText, Spinner, type SaveOutcome } from "@cove-extensions/ui-shared";
import { DryRunModal } from "./dry-run/DryRunModal";
import { FilenameSection } from "./FilenameSection";
import { LivePreviewPane } from "./LivePreviewPane";
import { insertAtCursor, TemplateFocusContext } from "./TemplateInput";
import { WhatGetsRenamedSection } from "./WhatGetsRenamedSection";
import { RunAutomationSection } from "./RunAutomationSection";
import { TokenSettingsSection } from "./TokenSettingsSection";
import { DestinationRoutingSection } from "./DestinationRoutingSection";
import { useLibraryPaths } from "./useLibraryPaths";
import { AdvancedSection } from "./AdvancedSection";
import { canSave, useRenamerOptions, type SaveBarState } from "./useRenamerOptions";
import { useRenamePreview } from "./useRenamePreview";
import { useRenameLibrary } from "./useRenameLibrary";

function Headline({ title, detail }: Readonly<{ title: string; detail: string }>) {
  return (
    <>
      <div className="text-sm font-semibold text-foreground">{title}</div>
      <div className="mt-0.5 text-xs text-secondary">{detail}</div>
    </>
  );
}

function barSummary(state: SaveBarState): ReactNode {
  switch (state.kind) {
    case "recovered":
      return (
        <Headline
          title="Defaults not saved yet"
          detail="Save to replace your saved settings with the defaults."
        />
      );
    case "blocked":
      return (
        <Headline title="Saving is paused" detail="See the message at the top of this page." />
      );
    case "unsaved":
      return (
        <Headline
          title="Unsaved changes"
          detail="Renames don't use these changes until you save."
        />
      );
    case "failed":
    case "saved":
      return null;
  }
}

function barOutcome(state: SaveBarState): SaveOutcome {
  switch (state.kind) {
    case "failed":
      return {
        kind: "failed",
        message: `Couldn't save settings: ${state.detail}. Your changes are still here; try Save again.`,
      };
    case "saved":
      return { kind: "saved", message: "Settings saved." };
    case "recovered":
    case "blocked":
    case "unsaved":
      return { kind: "none" };
  }
}

export function RenamePage() {
  const {
    options,
    loading,
    loadError,
    saving,
    saveBar,
    recoveredFromBadBlob,
    pendingNameMigration,
    pendingDestinationMigration,
    dirty,
    load,
    onSave,
    discard,
    set,
    setMulti,
  } = useRenamerOptions();
  const { preview, previewError } = useRenamePreview(options, loading);
  const [dryRunOpen, setDryRunOpen] = useState(false);
  const closeDryRun = useCallback(() => setDryRunOpen(false), []);
  const { renamingLibrary, runLibraryFeedback, renameProgress, renameLibrary, runStartedAt } =
    useRenameLibrary(closeDryRun);
  const library = useLibraryPaths();

  const filenameRef = useRef<HTMLInputElement>(null);
  const lastTemplateRef = useRef<HTMLInputElement>(null);
  const rememberTemplate = useCallback((field: HTMLInputElement | null) => {
    lastTemplateRef.current = field;
  }, []);

  // Only while there is nothing to edit: a later read can fail while the user has unsaved edits on
  // screen.
  if (loadError && options === null) {
    return (
      <div className="space-y-3">
        <p>
          <StatusText kind="error">Couldn't load your saved settings: {loadError}.</StatusText>
        </p>
        <div>
          <Button variant="ghost" onClick={() => void load()}>
            Retry
          </Button>
        </div>
      </div>
    );
  }

  if (loading || options === null) {
    return (
      <div className="flex items-center gap-2 text-sm text-secondary">
        <Spinner />
        Loading settings…
      </div>
    );
  }

  const insertToken = (token: string) => {
    // A field can be gone by now, such as the one of a kind that no longer has its own folder.
    const last = lastTemplateRef.current;
    const field = last?.isConnected ? last : filenameRef.current;
    if (field !== null) insertAtCursor(field, token);
  };

  return (
    <TemplateFocusContext value={rememberTemplate}>
      <div className="space-y-6">
        {loadError ? (
          <p>
            <StatusText kind="error">
              Couldn&apos;t refresh your saved settings: {loadError}. This page shows the last ones
              it loaded.
            </StatusText>
          </p>
        ) : null}

        {recoveredFromBadBlob ? (
          <p>
            <StatusText kind="error">
              Your saved settings couldn't be read, so this page shows the defaults. Check them
              before you save, because that replaces your saved settings.
            </StatusText>
          </p>
        ) : null}

        {pendingNameMigration ? (
          <p>
            <StatusText kind="error">
              Restart Cove, then reload this page. Your tag and performer rules need a one-time
              conversion, which runs when Cove starts. You can't save until then, because saving
              would overwrite them.
            </StatusText>
          </p>
        ) : null}

        {pendingDestinationMigration ? (
          <p>
            <StatusText kind="error">
              Make sure Cove has a library path, restart Cove, then reload this page. Your
              destination folders need a one-time conversion, which runs when Cove starts. You can't
              save until then, because saving would overwrite them.
            </StatusText>
          </p>
        ) : null}

        {/* The preview sticks within this grid, so the other panels sit outside it. */}
        <div className="grid grid-cols-1 gap-6 lg:grid-cols-3">
          <FilenameSection
            library={library}
            options={options}
            set={set}
            insertToken={insertToken}
            filenameRef={filenameRef}
          />
          <LivePreviewPane preview={preview} previewError={previewError} />
        </div>

        <RunAutomationSection
          options={options}
          set={set}
          dirty={dirty}
          renamingLibrary={renamingLibrary}
          runLibraryFeedback={runLibraryFeedback}
          runStartedAt={runStartedAt}
          onDryRun={() => setDryRunOpen(true)}
          onRenameAll={renameLibrary}
        />

        {dryRunOpen ? (
          <DryRunModal
            options={options}
            dirty={dirty}
            onClose={closeDryRun}
            onRenameAll={renameLibrary}
            renaming={renamingLibrary}
            renameProgress={renameProgress}
          />
        ) : null}

        <WhatGetsRenamedSection options={options} set={set} />

        <TokenSettingsSection
          options={options}
          set={set}
          setMulti={setMulti}
          insertToken={insertToken}
        />

        <DestinationRoutingSection options={options} set={set} library={library} />

        <AdvancedSection options={options} set={set} />

        {/* The bar and the dialog have the same z-index and the bar comes later, so it would cover
          the dialog. Defaults in place of unreadable settings are not an edit, so there is nothing
          to discard. */}
        {dryRunOpen || saveBar === null ? null : (
          <SaveBar
            dirty={saveBar.kind !== "saved"}
            saving={saving}
            canSave={canSave(saveBar)}
            canDiscard={saveBar.kind !== "recovered"}
            summary={barSummary(saveBar)}
            outcome={barOutcome(saveBar)}
            onSave={onSave}
            onDiscard={discard}
          />
        )}
      </div>
    </TemplateFocusContext>
  );
}
