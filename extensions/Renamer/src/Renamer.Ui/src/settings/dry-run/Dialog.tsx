/** Cove's `ConfirmDialog` has a fixed narrow width, too small for the rows of a dry run. */
import { useCallback, useRef, type ReactNode } from "react";
import { useOverlayKeys } from "@cove-extensions/ui-shared";

export function Dialog({
  titleId,
  describedById,
  pending = false,
  onCancel,
  children,
}: Readonly<{
  titleId: string;
  describedById?: string;
  /** While true, Escape and a click on the backdrop do nothing. */
  pending?: boolean;
  onCancel: () => void;
  children: ReactNode;
}>) {
  const panelRef = useRef<HTMLDivElement>(null);

  const requestCancel = useCallback(() => {
    if (!pending) onCancel();
  }, [pending, onCancel]);

  // The backdrop below has its own `onClick`. The hook listens on the whole document, so it would
  // also close on a click on one of Cove's overlays.
  useOverlayKeys(panelRef, {
    nav: "dialog",
    onClose: requestCancel,
    enabled: !pending,
    closeOnOutsideClick: false,
  });

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center">
      <div className="fixed inset-0 bg-black/60" onClick={requestCancel} aria-hidden="true" />
      {/* The overlay hook in ui-shared owns focus and Escape, so this is not a native <dialog>. */}
      <div // NOSONAR
        ref={panelRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-describedby={describedById}
        className="relative mx-4 w-full max-w-5xl rounded-lg border border-border bg-surface p-6 shadow-xl"
      >
        {children}
      </div>
    </div>
  );
}

export function ErrorBox({ children }: Readonly<{ children: ReactNode }>) {
  return (
    <div className="rounded border border-red-700 bg-red-950/60 px-3 py-2 text-sm text-red-200">
      {children}
    </div>
  );
}
