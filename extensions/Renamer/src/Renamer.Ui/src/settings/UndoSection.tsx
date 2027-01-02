import { useState } from "react";
import { ConfirmDialog } from "@cove/runtime/components";
import { Undo2 } from "lucide-react";

import { Button, GROUPED_BUTTON_CLASS, StatusText, Spinner } from "@cove-extensions/ui-shared";
import { buildUndoStatus, type UndoFeedback } from "./undoMessages";
import { useLastBatch } from "./useLastBatch";

const STATUS_ROW_CLASS = "flex flex-wrap items-center gap-3";
const STATUS_LINE_CLASS = "min-w-full flex-1 text-sm sm:min-w-0";

type UndoStatus = ReturnType<typeof buildUndoStatus>;

function UndoStatusRow({
  loading,
  summaryError,
  onRetry,
  status,
  hasUndoable,
  undoing,
  onUndo,
}: Readonly<{
  loading: boolean;
  summaryError: string | null;
  onRetry: () => void;
  status: UndoStatus;
  hasUndoable: boolean;
  undoing: boolean;
  onUndo: () => void;
}>) {
  if (loading) {
    return (
      <div className="flex items-center gap-2 text-sm text-secondary">
        <Spinner />
        Checking for a recent rename…
      </div>
    );
  }

  if (summaryError) {
    return (
      <div className={STATUS_ROW_CLASS}>
        <span className={STATUS_LINE_CLASS}>
          <StatusText kind="error">
            Couldn&apos;t check for a recent rename: {summaryError}.
          </StatusText>
        </span>
        <Button variant="ghost" className={GROUPED_BUTTON_CLASS} onClick={onRetry}>
          Retry
        </Button>
      </div>
    );
  }

  if (hasUndoable && status) {
    return (
      <div className={STATUS_ROW_CLASS}>
        <span className={`${STATUS_LINE_CLASS} text-foreground`}>Last rename: {status.line}</span>
        <Button
          variant="ghost"
          className={GROUPED_BUTTON_CLASS}
          onClick={onUndo}
          disabled={undoing}
        >
          <Undo2 className="h-4 w-4" />
          Undo last rename
        </Button>
      </div>
    );
  }

  return (
    <p className="text-sm text-secondary">
      {status ? `Last rename: ${status.line}` : "No rename to undo."}
    </p>
  );
}

export function UndoSection() {
  const { summary, loadedAtMs, loading, error: summaryError, reload, undo } = useLastBatch();
  const [confirming, setConfirming] = useState(false);
  const [undoing, setUndoing] = useState(false);
  const [feedback, setFeedback] = useState<UndoFeedback | null>(null);

  // An expired batch keeps its line, so that the page does not read as if there was never a rename.
  const status = buildUndoStatus(summary, loadedAtMs);
  const remaining = status?.remaining ?? 0;
  const hasUndoable = status !== null && !status.expired;

  async function onUndo() {
    setUndoing(true);
    setFeedback(null);
    setFeedback(await undo());
    setUndoing(false);
    setConfirming(false);
  }

  return (
    <div id="rename-undo-section" className="mt-3 space-y-3">
      {/* Outside the row, so that a failed read of the last rename does not hide what the undo did. */}
      {feedback ? (
        <p role="status" aria-live="polite">
          <StatusText kind={feedback.kind}>{feedback.text}</StatusText>
        </p>
      ) : null}

      <UndoStatusRow
        loading={loading}
        summaryError={summaryError}
        onRetry={reload}
        status={status}
        hasUndoable={hasUndoable}
        undoing={undoing}
        onUndo={() => setConfirming(true)}
      />

      <ConfirmDialog
        open={confirming}
        title="Undo last rename?"
        message={
          remaining === 1
            ? "This moves 1 file back to its original name and folder. You can't reverse this."
            : `This moves ${String(remaining)} files back to their original names and folders. You can't reverse this.`
        }
        confirmLabel={`Undo ${String(remaining)} rename${remaining === 1 ? "" : "s"}`}
        destructive
        isPending={undoing}
        onConfirm={onUndo}
        onCancel={() => setConfirming(false)}
      />
    </div>
  );
}
