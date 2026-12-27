/**
 * The one place that draws Cove's entity multi-selector.
 *
 * Cove's create row is on by default. It is turned off here, because it would add a real entity to
 * the library from a settings page.
 *
 * A `FieldGroup` and not a label: the selector draws each chip's Remove button before its input, so
 * a click on a label would remove a chip.
 */
import { EntityReferenceMultiSelector, type EntityReferenceType } from "@cove/runtime/components";

import { FieldGroup, INPUT_CLASS } from "@cove-extensions/ui-shared";

type SelectorProps = Parameters<typeof EntityReferenceMultiSelector>[0];

export function EntitySelectField({
  entityType,
  label,
  labelStyle,
  values,
  onChange,
  placeholder,
  excludeIds,
}: Readonly<{
  entityType: EntityReferenceType;
  label: string;
  labelStyle?: "micro" | "group";
  values: number[];
  onChange: (values: number[]) => void;
  placeholder?: string;
  excludeIds?: Iterable<number>;
}>) {
  const declared: SelectorProps = {
    entityType,
    values,
    onChange,
    placeholder,
    excludeIds,
    inputAriaLabel: label,
    allowCreate: false,
    inputClassName: INPUT_CLASS,
  };

  return (
    <FieldGroup label={label} labelStyle={labelStyle}>
      <EntityReferenceMultiSelector {...declared} />
    </FieldGroup>
  );
}
