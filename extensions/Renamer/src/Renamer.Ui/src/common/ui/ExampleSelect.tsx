import { INPUT_CLASS, TextInput } from "@cove-extensions/ui-shared";

const CUSTOM_SENTINEL = "__custom__";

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
