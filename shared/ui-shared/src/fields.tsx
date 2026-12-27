/**
 * Cove exports `Field`, `TextInput`, `TextArea`, `NumberInput` and `SelectInput` from
 * `@cove/runtime/components`. What they do not do:
 *
 * - `Field` draws its label beside the control and ties it to nothing.
 * - `TextInput` takes no `id`, `aria-label`, ref or `onFocus`, and has no mono variant.
 * - `NumberInput` does not clamp to min and max, and cannot show a zero as blank.
 *
 * Cove exports no general button or toggle, only ones with a fixed purpose: `SaveButton`,
 * `FilterButton`, `PopoverButton` and `CardSelectionToggle`.
 *
 * Every class here must be one that Cove's own source uses, because Cove's Tailwind build does not
 * read this bundle.
 */
import type { ReactNode } from "react";
import { useId } from "react";

export const INPUT_CLASS =
  "w-full rounded-xl border border-border bg-card px-3 py-2 text-sm text-foreground focus:border-accent focus:outline-none";

const CUSTOM_SENTINEL = "__custom__";

const LABEL_CLASS = "text-xs font-medium uppercase tracking-wide text-muted";

export const HELPER_CLASS = "text-xs text-secondary";

export const VALUE_MONO_CLASS = "font-mono text-sm text-foreground";

const GROUP_LABEL_CLASS = "mb-1 block text-sm text-secondary";

export type FieldLabelStyle = "micro" | "group";

const FIELD_LABEL_CLASS: Record<FieldLabelStyle, string> = {
  micro: `mb-1 block ${LABEL_CLASS}`,
  group: GROUP_LABEL_CLASS,
};

/**
 * The helper stays outside the label, because a control's accessible name is the whole text of its
 * label. Pass `describedBy` to the control, so the helper is read as its description.
 */
export function Field({
  label,
  helper,
  labelStyle = "micro",
  children,
}: Readonly<{
  label: string;
  helper?: string;
  labelStyle?: FieldLabelStyle;
  children: (controlId: string, describedById: string | undefined) => ReactNode;
}>) {
  const controlId = useId();
  const helperId = useId();
  return (
    <div className="block text-sm">
      {label ? (
        <label htmlFor={controlId} className={FIELD_LABEL_CLASS[labelStyle]}>
          {label}
        </label>
      ) : null}
      {children(controlId, helper ? helperId : undefined)}
      {helper ? (
        <span id={helperId} className={`mt-1 block ${HELPER_CLASS}`}>
          {helper}
        </span>
      ) : null}
    </div>
  );
}

/**
 * For anything that is not one labelable control, such as a chip row or an entity selector. A click
 * anywhere in a `<label>` activates its first labelable descendant, which there is a chip or a
 * Remove button, so the heading is not a label.
 *
 * The group's name does not reach the controls inside it. Each one needs its own.
 */
export function FieldGroup({
  label,
  helper,
  helperPosition = "below",
  labelStyle = "micro",
  children,
}: Readonly<{
  label: string;
  helper?: string;
  helperPosition?: "above" | "below";
  labelStyle?: FieldLabelStyle;
  children: ReactNode;
}>) {
  const labelId = useId();
  const helperId = useId();
  const helperLine = helper ? (
    <span
      id={helperId}
      className={`${helperPosition === "above" ? "mb-2" : "mt-1"} block ${HELPER_CLASS}`}
    >
      {helper}
    </span>
  ) : null;
  return (
    <fieldset
      className="block min-w-0 text-sm"
      aria-labelledby={label ? labelId : undefined}
      aria-describedby={helper ? helperId : undefined}
    >
      {label ? (
        <span id={labelId} className={FIELD_LABEL_CLASS[labelStyle]}>
          {label}
        </span>
      ) : null}
      {helperPosition === "above" ? helperLine : null}
      {children}
      {helperPosition === "below" ? helperLine : null}
    </fieldset>
  );
}

export function TextInput({
  value,
  onChange,
  onFocus,
  placeholder,
  mono = false,
  inputRef,
  ariaLabel,
  id,
  describedBy,
  invalid,
}: Readonly<{
  value: string;
  onChange: (value: string) => void;
  onFocus?: () => void;
  placeholder?: string;
  mono?: boolean;
  inputRef?: React.Ref<HTMLInputElement>;
  ariaLabel?: string;
  id?: string;
  /** Ids of the texts that describe this control, separated by spaces. */
  describedBy?: string;
  invalid?: boolean;
}>) {
  return (
    <input
      ref={inputRef}
      id={id}
      type="text"
      value={value}
      placeholder={placeholder}
      aria-label={ariaLabel}
      aria-describedby={describedBy}
      aria-invalid={invalid}
      onChange={(e) => onChange(e.target.value)}
      onFocus={onFocus}
      className={mono ? `${INPUT_CLASS} font-mono` : INPUT_CLASS}
    />
  );
}

function numberInputValue(value: number, blankWhenZero?: boolean): number | "" {
  if (Number.isNaN(value)) return "";
  if (blankWhenZero === true && value === 0) return "";
  return value;
}

export function NumberInput({
  value,
  onChange,
  min,
  max,
  placeholder,
  blankWhenZero,
  id,
  describedBy,
}: Readonly<{
  value: number;
  onChange: (value: number) => void;
  min?: number;
  max?: number;
  placeholder?: string;
  /**
   * For a field whose zero means unset: it renders blank, and the placeholder says what that means.
   */
  blankWhenZero?: boolean;
  id?: string;
  describedBy?: string;
}>) {
  return (
    <input
      id={id}
      type="number"
      aria-describedby={describedBy}
      value={numberInputValue(value, blankWhenZero)}
      placeholder={placeholder}
      min={min}
      max={max}
      onChange={(e) => {
        if (e.target.value === "") {
          onChange(0);
          return;
        }
        let next = Number(e.target.value);
        if (max !== undefined && next > max) next = max;
        if (min !== undefined && next < min) next = min;
        onChange(next);
      }}
      className={`themed-number-input ${INPUT_CLASS}`}
    />
  );
}

export function Select<T extends string>({
  value,
  onChange,
  options,
  disabled = false,
  ariaLabel,
  id,
  describedBy,
}: Readonly<{
  value: T;
  onChange: (value: T) => void;
  /** A disabled option can stay selected, and cannot be chosen. */
  options: readonly { value: T; label: string; disabled?: boolean }[];
  disabled?: boolean;
  ariaLabel?: string;
  id?: string;
  describedBy?: string;
}>) {
  return (
    <select
      id={id}
      aria-describedby={describedBy}
      value={value}
      disabled={disabled}
      aria-label={ariaLabel}
      onChange={(e) => onChange(e.target.value as T)}
      className={`${INPUT_CLASS} disabled:opacity-60`}
    >
      {options.map((o) => (
        <option key={o.value} value={o.value} disabled={o.disabled}>
          {o.label}
        </option>
      ))}
    </select>
  );
}

export interface ExampleOption {
  value: string;
  example: string;
}

/**
 * A value that matches no option selects `Custom…` and shows it in the input, so a customised value
 * is never lost.
 */
export function ExampleSelect({
  value,
  onChange,
  options,
  customPlaceholder,
  ariaLabel,
}: Readonly<{
  value: string;
  onChange: (value: string) => void;
  options: readonly ExampleOption[];
  customPlaceholder?: string;
  // Names both the select and the custom input.
  ariaLabel?: string;
}>) {
  const matched = options.find((o) => o.value === value);
  const isCustom = matched === undefined;
  const selectValue = isCustom ? CUSTOM_SENTINEL : value;
  const helperExample = matched ? `${matched.value} → ${matched.example}` : value;

  return (
    <div>
      <select
        value={selectValue}
        aria-label={ariaLabel}
        onChange={(e) => {
          const v = e.target.value;
          if (v === CUSTOM_SENTINEL) {
            if (!isCustom) onChange("");
          } else {
            onChange(v);
          }
        }}
        className={INPUT_CLASS}
      >
        {options.map((o) => (
          <option key={o.value} value={o.value}>
            {o.value} → {o.example}
          </option>
        ))}
        <option value={CUSTOM_SENTINEL}>Custom…</option>
      </select>
      {isCustom ? (
        <div className="mt-2">
          <TextInput
            value={value}
            onChange={onChange}
            placeholder={customPlaceholder}
            ariaLabel={ariaLabel}
            mono
          />
        </div>
      ) : (
        <span className="mt-1 block font-mono text-xs text-secondary">{helperExample}</span>
      )}
    </div>
  );
}

export function Toggle({
  label,
  checked,
  onChange,
  helper,
  ariaLabel,
  describedBy,
  disabled,
}: Readonly<{
  label: ReactNode;
  checked: boolean;
  onChange: (checked: boolean) => void;
  helper?: string;
  ariaLabel?: string;
  /** Ids of the texts that describe the switch, where there is no `helper`. */
  describedBy?: string;
  disabled?: boolean;
}>) {
  const id = useId();
  const helperId = useId();
  return (
    <div>
      <label
        htmlFor={id}
        className={`flex items-center gap-2 text-sm ${disabled === true ? "text-muted" : "text-secondary"}`}
        // A disabled switch leaves the hover to the title a caller put around it, which says why it
        // is unavailable. The nearest title wins.
        title={disabled === true ? undefined : helper}
      >
        <button
          id={id}
          type="button"
          role="switch"
          aria-checked={checked}
          aria-label={label ? undefined : ariaLabel}
          aria-describedby={helper ? helperId : describedBy}
          disabled={disabled}
          onClick={() => onChange(!checked)}
          className={`inline-flex h-5 w-9 items-center rounded-full transition-colors disabled:opacity-60 focus:outline-none focus:ring-2 focus:ring-accent ${
            checked ? "bg-accent" : "border border-border"
          }`}
          // The off track needs a colour that differs from the card and from the surface.
          style={checked ? undefined : { backgroundColor: "var(--color-border)" }}
        >
          <span
            className="inline-block h-4 w-4 rounded-full bg-white transition-transform"
            // Inline, because Cove's stylesheet has no `translate-x` class for these offsets.
            style={{
              transform: checked ? "translateX(1rem)" : "translateX(0.125rem)",
            }}
          />
        </button>
        {label ? <span>{label}</span> : null}
      </label>
      {helper ? (
        <p id={helperId} className={`mt-1 ${HELPER_CLASS}`}>
          {helper}
        </p>
      ) : null}
    </div>
  );
}

const FOCUS_RING = "focus:outline-none focus:ring-2 focus:ring-accent";

/** Without display and width classes, for a control that draws its own `<button>`. */
export const BUTTON_CLASS: Readonly<Record<"primary" | "ghost", string>> = {
  primary: `items-center gap-2 rounded-lg bg-accent px-4 py-2 text-sm font-medium text-white hover:bg-accent-hover disabled:opacity-60 aria-disabled:opacity-60 ${FOCUS_RING}`,
  ghost: `items-center gap-1.5 rounded-lg border border-border bg-card px-3 py-2 text-sm font-medium text-secondary hover:border-accent/50 hover:bg-card-hover hover:text-foreground disabled:opacity-60 aria-disabled:opacity-60 ${FOCUS_RING}`,
};

export function Button({
  variant = "primary",
  children,
  onClick,
  disabled,
}: Readonly<{
  variant?: "primary" | "ghost";
  children: ReactNode;
  onClick: () => void;
  disabled?: boolean;
}>) {
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={disabled}
      className={`inline-flex ${BUTTON_CLASS[variant]}`}
    >
      {children}
    </button>
  );
}
