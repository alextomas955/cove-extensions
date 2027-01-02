import { useId, type ReactNode } from "react";
import { Field, HELPER_CLASS } from "@cove-extensions/ui-shared";

/** On a phone the button has a line of its own, below the helper, so the field shows a whole address. */
export function FieldWithButton({
  label,
  helper,
  renderField,
  busy,
  children,
}: Readonly<{
  label: string;
  helper?: string;
  renderField: (controlId: string, describedById: string | undefined) => ReactNode;
  busy?: boolean;
  children: ReactNode;
}>) {
  const helperId = useId();
  return (
    <Field label={label}>
      {(id) => (
        <div className="flex flex-col gap-3 sm:flex-row sm:flex-wrap sm:items-center">
          <div className="min-w-0 sm:flex-1">
            {renderField(id, helper === undefined ? undefined : helperId)}
          </div>
          <div className="order-2 flex flex-wrap items-center gap-3 sm:order-none" aria-busy={busy}>
            {children}
          </div>
          {helper !== undefined && (
            <span
              id={helperId}
              className={`order-1 -mt-2 block basis-full sm:order-none ${HELPER_CLASS}`}
            >
              {helper}
            </span>
          )}
        </div>
      )}
    </Field>
  );
}
