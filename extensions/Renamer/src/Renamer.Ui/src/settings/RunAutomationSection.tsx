import type { SetOption } from "./useRenamerOptions";
import { useState } from "react";
import { ConfirmDialog } from "@cove/runtime/components";
import { AlertTriangle } from "lucide-react";

import { type RenamerOptions } from "./options";
import {
  Toggle,
  SectionCard,
  Button,
  GROUPED_BUTTON_CLASS,
  HueText,
  StatusText,
  Spinner,
} from "@cove-extensions/ui-shared";
import type { RenameLibraryBanner } from "./renameLibraryBanner";
import { UndoSection } from "./UndoSection";

interface RunAutomationSectionProps {
  options: RenamerOptions;
  set: SetOption;
  dirty: boolean;
  renamingLibrary: boolean;
  runLibraryFeedback: RenameLibraryBanner | null;
  runStartedAt: number;
  onDryRun: () => void;
  onRenameAll: () => void;
}

export function RunAutomationSection({
  options,
  set,
  dirty,
  renamingLibrary,
  runLibraryFeedback,
  runStartedAt,
  onDryRun,
  onRenameAll,
}: Readonly<RunAutomationSectionProps>) {
  const [confirming, setConfirming] = useState(false);

  return (
    <SectionCard title="Run & automation">
      <div>
        <div className="flex flex-wrap items-start gap-4">
          <div className="min-w-full flex-1 sm:min-w-0">
            <div className="text-base font-semibold text-foreground">Run for the whole library</div>
            <p className="mt-1 text-sm text-secondary">
              Applies your rules to every matching item. Dry run only shows the changes.
            </p>
          </div>
          <div className="flex w-full shrink-0 flex-wrap items-center gap-3 sm:w-auto">
            <Button variant="ghost" className={GROUPED_BUTTON_CLASS} onClick={onDryRun}>
              Dry run
            </Button>
            <Button
              className={GROUPED_BUTTON_CLASS}
              onClick={() => setConfirming(true)}
              disabled={dirty || renamingLibrary}
            >
              {renamingLibrary ? <Spinner /> : null}
              Rename all files
            </Button>
          </div>
        </div>
        {dirty ? (
          <p className="mt-2 text-xs" role="status" aria-live="polite">
            <HueText hue="amber">
              <span className="flex items-start gap-1">
                <AlertTriangle className="h-3 w-3 shrink-0" />
                <span>
                  Rename all files uses your saved settings, so save first. Dry run already uses
                  your changes.
                </span>
              </span>
            </HueText>
          </p>
        ) : null}
        {runLibraryFeedback ? (
          <p className="mt-3" role="status" aria-live="polite">
            <StatusText kind={runLibraryFeedback.kind}>
              {runLibraryFeedback.kind === "success" ? "✓ " : null}
              {runLibraryFeedback.kind === "warning" ? (
                <AlertTriangle className="mr-1 inline h-3 w-3" />
              ) : null}
              {runLibraryFeedback.text}
            </StatusText>
          </p>
        ) : null}
        {/* A new run starts it again, because what an earlier undo did would read as part of this run. */}
        <UndoSection key={runStartedAt} />
      </div>
      <div className="border-t border-border pt-4">
        <Toggle
          label="Auto-rename on update"
          checked={options.autoRenamerOnUpdate}
          onChange={(v) => set("autoRenamerOnUpdate", v)}
          helper="Renames a video or image when its metadata changes, without a preview. Files also move when your settings give them a new folder."
        />
      </div>
      <ConfirmDialog
        open={confirming}
        title="Rename all files?"
        message={
          "This renames files of every kind you have not excluded, using your saved settings. Files also move when those settings give them a new folder.\n\n" +
          "To see the changes first, use Dry run.\n\n" +
          "You can undo the last rename for 7 days."
        }
        confirmLabel="Rename all files"
        destructive={false}
        onConfirm={() => {
          setConfirming(false);
          onRenameAll();
        }}
        onCancel={() => setConfirming(false)}
      />
    </SectionCard>
  );
}
