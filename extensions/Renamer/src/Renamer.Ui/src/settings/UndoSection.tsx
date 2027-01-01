import { useState } from "react";
import { ConfirmDialog } from "@cove/runtime/components";
import { Undo2 } from "lucide-react";

import { Button, GROUPED_BUTTON_CLASS, StatusText, Spinner } from "@cove-extensions/ui-shared";
import { EXTENSION_ID } from "../common/lib/extension";
import { buildUndoStatus, type UndoFeedback } from "./undoMessages";
import { useLastBatch } from "./useLastBatch";

const STATUS_ROW_CLASS = "flex flex-wrap items-center gap-3 sm:justify-end";

type UndoStatus = ReturnType<typeof buildUndoStatus>;

function UndoStatusRow({
  loading,
  summaryError,
  onRetry,
  status,
  hasUndoable,
  feedback,
  undoing,
  onUndo,
}: Readonly<{
  loading: boolean;
  summaryError: string | null;
  onRetry: () => void;
  status: UndoStatus;
  hasUndoable: boolean;
  feedback: UndoFeedback | null;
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

  const feedbackLine = feedback ? (
    <StatusText kind={feedback.kind}>{feedback.text}</StatusText>
  ) : null;

  // An undo reads the summary again when it ends, so a failed read must not hide what the undo did.
  if (summaryError) {
    return (
      <div className={STATUS_ROW_CLASS}>
        {feedbackLine}
        <StatusText kind="error">
          Couldn&apos;t check for a recent rename: {summaryError}.
        </StatusText>
        <Button variant="ghost" className={GROUPED_BUTTON_CLASS} onClick={onRetry}>
          Retry
        </Button>
      </div>
    );
  }

  if (hasUndoable && status) {
    return (
      <div className={STATUS_ROW_CLASS}>
        {feedbackLine}
        <span className="min-w-full text-sm text-foreground sm:min-w-0">
          Last rename: {status.line}
        </span>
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
    <div className={STATUS_ROW_CLASS}>
      {feedbackLine}
      <span className="text-sm text-secondary">
        {status ? `Last rename: ${status.line}` : "No rename to undo."}
      </span>
    </div>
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
    <div
      id="rename-undo-section"
      className="flex flex-wrap items-center justify-between gap-3 border-t border-border pt-4"
    >
      <p className="text-xs text-secondary">
        Undo reverts the most recent rename that still has files to put back.{" "}
        <span aria-hidden="true">·</span> <span className="font-mono">{EXTENSION_ID}</span>
      </p>

      <div className="w-full min-w-0 sm:w-auto">
        <UndoStatusRow
          loading={loading}
          summaryError={summaryError}
          onRetry={reload}
          status={status}
          hasUndoable={hasUndoable}
          feedback={feedback}
          undoing={undoing}
          onUndo={() => setConfirming(true)}
        />
      </div>

      <ConfirmDialog
        open={confirming}
        title="Undo last rename?"
        message={`This moves ${String(remaining)} file${remaining === 1 ? "" : "s"} back to their original names. This can't be undone again.`}
        confirmLabel={`Undo ${String(remaining)} rename${remaining === 1 ? "" : "s"}`}
        destructive
        isPending={undoing}
        onConfirm={onUndo}
        onCancel={() => setConfirming(false)}
      />
    </div>
  );
}
