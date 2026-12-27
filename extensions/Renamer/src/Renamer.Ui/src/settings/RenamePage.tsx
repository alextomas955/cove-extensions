/**
 * The Renamer settings page. The host renders its tab with page layout and no card around it, so this
 * owns the whole canvas: a stack of titled cards, the undo footer and a sticky save bar. It holds only
 * cross-section glue: the template inputs a token chip inserts into, and the empty-sample advisory
 * from the live preview.
 */
import { useCallback, useRef, useState, type ReactNode } from "react";

import { Button, SaveBar, StatusText, Spinner, type SaveOutcome } from "@cove-extensions/ui-shared";
import { UndoSection } from "./UndoSection";
import { DryRunModal } from "./dry-run/DryRunModal";
import { FilenameSection } from "./FilenameSection";
import { LivePreviewPane } from "./LivePreviewPane";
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
          title="Recovered settings not stored yet"
          detail="Your saved settings couldn't be read. Save to replace them with the defaults shown."
        />
      );
    case "blocked":
      return (
        <Headline
          title="Saving is paused"
          detail={`${
            state.migration === "name"
              ? "Your tag and performer rules are"
              : "Your destination folders are"
          } waiting for a one-time conversion. Restart Cove, then reload this page.`}
        />
      );
    case "unsaved":
      return <Headline title="Unsaved changes" detail="Nothing on disk changes until you save." />;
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
  const closeDryRun = useCallback(() => {
    setDryRunOpen(false);
  }, []);
  const { renamingLibrary, runLibraryFeedback, renameProgress, renameLibrary } =
    useRenameLibrary(closeDryRun);
  const library = useLibraryPaths();

  // Last-focused template input, so a token chip inserts at its caret.
  const filenameRef = useRef<HTMLInputElement>(null);
  const folderRef = useRef<HTMLInputElement>(null);
  const activeTemplateRef = useRef<"filename" | "folder">("filename");

  // Only while there is nothing to edit. A later read can fail with a document still in hand, and
  // blanking the panel there takes the user's unsaved edits off screen.
  if (loadError && options === null) {
    return (
      <div className="space-y-3">
        <StatusText kind="error">Couldn't load your saved settings: {loadError}. Retry.</StatusText>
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
    const which = activeTemplateRef.current;
    const el = which === "folder" ? folderRef.current : filenameRef.current;
    const key: "filenameTemplate" | "folderTemplate" =
      which === "folder" ? "folderTemplate" : "filenameTemplate";
    const current = options[key];
    if (el && typeof el.selectionStart === "number") {
      const start = el.selectionStart;
      const end = el.selectionEnd ?? start;
      const next = current.slice(0, start) + token + current.slice(end);
      set(key, next);
      requestAnimationFrame(() => {
        el.focus();
        const caret = start + token.length;
        el.setSelectionRange(caret, caret);
      });
    } else {
      set(key, current + token);
    }
  };

  // Read off the debounced /preview-sample result already loaded, so the advisory costs no request.
  const emptySamples = (preview ?? [])
    .filter((r) => r.flags.includes("empty"))
    .map((r) => r.sampleLabel);

  return (
    <div className="space-y-6">
      {loadError ? (
        <StatusText kind="error">
          Couldn&apos;t re-read your saved settings: {loadError}. What&apos;s shown is the last copy
          this page has.
        </StatusText>
      ) : null}

      {recoveredFromBadBlob ? (
        <StatusText kind="error">
          Your saved settings couldn't be read and have been reset to defaults. Review the options
          below and save to store a clean copy.
        </StatusText>
      ) : null}

      {pendingNameMigration ? (
        <StatusText kind="error">
          Your tag and performer rules are still stored by name and are waiting for a one-time
          conversion that runs when Cove starts. Saving is disabled until then, because this page
          can't show those rules and would replace them. Restart Cove, then reload this page.
        </StatusText>
      ) : null}

      {pendingDestinationMigration ? (
        <StatusText kind="error">
          Your destination folders are still stored as plain paths and are waiting for a one-time
          conversion that runs when Cove starts. Saving is disabled until then, because this page
          can't show those folders and would replace them. The conversion needs at least one library
          path configured in Cove; add one if there is none, then restart Cove and reload this page.
        </StatusText>
      ) : null}

      {/* Every other panel renders as a full-width sibling below this grid, so the preview's sticky
          containing block is that column's height, not the whole page. Standard grid-cols-3 and
          col-span-2 only: the host stylesheet carries no arbitrary [..] values. */}
      <div className="grid grid-cols-1 gap-6 lg:grid-cols-3">
        <FilenameSection
          library={library}
          options={options}
          set={set}
          insertToken={insertToken}
          filenameRef={filenameRef}
          folderRef={folderRef}
          activeTemplateRef={activeTemplateRef}
          emptySamples={emptySamples}
        />
        <LivePreviewPane preview={preview} previewError={previewError} />
      </div>

      <WhatGetsRenamedSection options={options} set={set} />

      <RunAutomationSection
        options={options}
        set={set}
        dirty={dirty}
        renamingLibrary={renamingLibrary}
        runLibraryFeedback={runLibraryFeedback}
        onDryRun={() => {
          setDryRunOpen(true);
        }}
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

      <TokenSettingsSection
        options={options}
        set={set}
        setMulti={setMulti}
        insertToken={insertToken}
      />

      <DestinationRoutingSection options={options} set={set} library={library} />

      <AdvancedSection options={options} set={set} />

      <UndoSection />

      {/* The bar and the dialog are at the same layer, and this one is the later sibling, so with
          the dialog open the bar would paint over it. Recovery offers defaults in place of a
          document the server could not read, so there is no edit for Discard to take back. */}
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
  );
}
