/**
 * Stand-ins for `@cove/runtime/components`, which only Cove's import map serves.
 *
 * The selector draws each chip's Remove button before the search input, as Cove's does. A label
 * around it would name that button, which is what the settings naming test looks for.
 */

import { useEffect, useState } from "react";
import type * as Host from "@cove/runtime/components";

export const HOST_SELECTOR_MARK = "data-host-entity-selector";

/** @public */
export const EntityReferenceMultiSelector: typeof Host.EntityReferenceMultiSelector = ({
  values,
  placeholder,
  inputAriaLabel,
}) => (
  <div {...{ [HOST_SELECTOR_MARK]: "" }}>
    {values.map((id) => (
      <span key={id}>
        <button type="button" aria-label={`Remove ${String(id)}`}>
          x
        </button>
      </span>
    ))}
    <input type="text" placeholder={placeholder} aria-label={inputAriaLabel} />
  </div>
);

/** @public */
export const EntityReferenceValue: typeof Host.EntityReferenceValue = ({ value }) => (
  <span>{`entity ${String(value)}`}</span>
);

/** @public */
export const formatFileSize: typeof Host.formatFileSize = (bytes) =>
  `${(bytes / 1024 ** 3).toFixed(1)} GB`;

/** @public */
export const CoverImage: typeof Host.CoverImage = ({ alt, ...rest }) => <img alt={alt} {...rest} />;

/**
 * Like Cove's, it closes on Escape, and its close button has no name.
 *
 * @public
 */
export const EditModal: typeof Host.EditModal = ({ title, open, onClose, children }) => {
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") onClose();
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [onClose]);
  if (!open) return null;
  return (
    <div // NOSONAR
      role="dialog"
      aria-label={title}
    >
      <button type="button" onClick={onClose} />
      {children}
    </div>
  );
};

/** @public */
export const ConfirmDialog: typeof Host.ConfirmDialog = ({
  open,
  title,
  message,
  confirmLabel = "Delete",
  onConfirm,
  onCancel,
  showDeleteFile = false,
}) => {
  const [deleteFile, setDeleteFile] = useState(false);
  if (!open) return null;
  return (
    // Like Cove's ConfirmDialog, which is not a native <dialog>.
    <div // NOSONAR
      role="dialog"
      aria-label={title}
    >
      <p>{message}</p>
      {showDeleteFile && (
        <label>
          <input
            type="checkbox"
            checked={deleteFile}
            onChange={(event) => setDeleteFile(event.target.checked)}
          />{" "}
          Also delete file from disk
        </label>
      )}
      <button type="button" onClick={onCancel}>
        Cancel
      </button>
      <button type="button" onClick={() => void onConfirm({ deleteFile })}>
        {confirmLabel}
      </button>
    </div>
  );
};

/**
 * Like Cove's router, it changes the address and then announces it.
 *
 * @public
 */
export const navigateToUrl: typeof Host.navigateToUrl = (url) => {
  window.history.pushState(null, "", url);
  window.dispatchEvent(new Event("cove-locationchange"));
  return true;
};
