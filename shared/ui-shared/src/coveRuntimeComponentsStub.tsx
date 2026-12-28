/**
 * Stand-ins for `@cove/runtime/components`, which only Cove's import map serves.
 *
 * The selector draws each chip's Remove button before the search input, as Cove's does. A label
 * around it would name that button, which is what the settings naming test looks for.
 */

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
export const ConfirmDialog: typeof Host.ConfirmDialog = ({
  open,
  title,
  message,
  confirmLabel = "Delete",
  onConfirm,
  onCancel,
}) => {
  if (!open) return null;
  return (
    // Like Cove's ConfirmDialog, which is not a native <dialog>.
    <div // NOSONAR
      role="dialog"
      aria-label={title}
    >
      <p>{message}</p>
      <button type="button" onClick={onCancel}>
        Cancel
      </button>
      <button type="button" onClick={() => void onConfirm()}>
        {confirmLabel}
      </button>
    </div>
  );
};
