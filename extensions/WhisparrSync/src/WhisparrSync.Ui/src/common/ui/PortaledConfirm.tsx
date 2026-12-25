/**
 * Cove's confirmation dialog, confirmed with the action's own label.
 *
 * Portaled to the document, so no ancestor of the caller becomes the containing block of a dialog
 * that positions against the viewport. `destructive` is required because the host defaults it to
 * true and paints the confirm button red.
 */
import { createPortal } from "react-dom";
import { ConfirmDialog } from "@cove/runtime/components";

export function PortaledConfirm({
  label,
  title = label,
  message,
  destructive,
  onConfirm,
  onCancel,
}: Readonly<{
  /** The action's label, used as the confirm button and, without a `title`, as the title. */
  label: string;
  title?: string;
  message: string;
  /** True where the action starts downloads or cannot be undone from Cove. */
  destructive: boolean;
  onConfirm: () => void;
  onCancel: () => void;
}>) {
  return createPortal(
    <ConfirmDialog
      open
      title={title}
      confirmLabel={label}
      message={message}
      destructive={destructive}
      onConfirm={onConfirm}
      onCancel={onCancel}
    />,
    document.body,
  );
}
