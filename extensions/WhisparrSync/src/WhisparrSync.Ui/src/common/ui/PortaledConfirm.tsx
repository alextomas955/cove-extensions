/**
 * Portaled, so no ancestor becomes the containing block of a dialog placed against the viewport.
 * `destructive` is required because Cove defaults it to true and paints the confirm button red.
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
  /** Also the title where no `title` is given. */
  label: string;
  title?: string;
  message: string;
  /** True where Cove cannot undo the action. */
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
