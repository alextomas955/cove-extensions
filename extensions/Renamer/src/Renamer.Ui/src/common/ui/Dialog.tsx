/** Cove's `ConfirmDialog` takes only plain text, and is too narrow for a list of file names. */
import { useCallback, useRef, type ReactNode, type Ref } from "react";
import { CircleAlert } from "lucide-react";
import { hueColor, hueFrame, useLightScheme, useOverlayKeys } from "@cove-extensions/ui-shared";

import { useStackedLayout } from "../lib/useStackedLayout";

export function Dialog({
  titleId,
  title,
  describedById,
  pending = false,
  onCancel,
  footer,
  bodyRef,
  children,
}: Readonly<{
  titleId: string;
  title: string;
  describedById?: string;
  /** While true, Escape and a click on the backdrop do nothing. */
  pending?: boolean;
  onCancel: () => void;
  /** Stays in view while the body scrolls. */
  footer: ReactNode;
  bodyRef?: Ref<HTMLDivElement>;
  children: ReactNode;
}>) {
  const stacked = useStackedLayout();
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
    <div
      className="fixed inset-0 z-50 flex items-center justify-center"
      // The page's `space-y-6` puts a margin on it, which moves a fixed box.
      style={{ margin: 0 }}
    >
      <div className="fixed inset-0 bg-black/60" onClick={requestCancel} aria-hidden="true" />
      {/* The overlay hook in ui-shared owns focus and Escape, so this is not a native <dialog>. */}
      <div // NOSONAR
        ref={panelRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        aria-describedby={describedById}
        className={`relative flex w-full max-w-5xl flex-col bg-surface shadow-xl ${
          stacked ? "h-full" : "mx-4 max-h-[calc(100dvh-2rem)] rounded-lg border border-border p-6"
        }`}
      >
        <h2
          id={titleId}
          className={`mb-2 text-lg font-semibold text-foreground ${stacked ? "px-4 pt-4" : ""}`}
        >
          {title}
        </h2>
        <div
          ref={bodyRef}
          className={`min-h-0 overflow-y-auto overscroll-contain ${
            stacked ? "relative flex-1 px-4 pb-3" : "flex flex-col"
          }`}
        >
          {children}
        </div>
        <div
          className={stacked ? "space-y-3 border-t border-border px-4 pb-4 pt-3" : "mt-6 space-y-6"}
        >
          {footer}
        </div>
      </div>
    </div>
  );
}

export function ErrorBox({ children }: Readonly<{ children: ReactNode }>) {
  const light = useLightScheme();
  return (
    <div
      role="alert"
      className="flex items-start gap-2 rounded border px-3 py-2 text-sm"
      style={{ color: hueColor("red", light), ...hueFrame("red", light) }}
    >
      <CircleAlert className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
      <span className="min-w-0 break-words">{children}</span>
    </div>
  );
}
