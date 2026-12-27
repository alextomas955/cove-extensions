/**
 * A chip is a `button`, so none of these may sit under a `<label>`: a click on it would press the
 * first chip. Use `FieldGroup`.
 */
import { X } from "lucide-react";
import type { ReactNode } from "react";
import { useId, useRef, useState } from "react";

import { HELPER_CLASS, INPUT_CLASS, TextInput } from "@cove-extensions/ui-shared";

import {
  availableOptions,
  listEditors,
  nextActiveIndex,
  suggestionOptions,
  type ValueOption,
} from "../lib/primitivesLogic";

/**
 * Two sets of colours, and never both on one chip. Cove's stylesheet declares `.bg-card` after
 * `.bg-accent`, so a chip with both reads as unselected, whatever the order in its class attribute.
 */
const CHIP_BASE = "cursor-pointer rounded-lg border px-2 py-1 text-xs";

const CHIP_UNSELECTED =
  "border-border bg-card text-foreground hover:border-accent/50 hover:text-accent";

const CHIP_SELECTED = "border-accent bg-accent/15 text-foreground";

function chipClass(selected: boolean): string {
  return `${CHIP_BASE} ${selected ? CHIP_SELECTED : CHIP_UNSELECTED}`;
}

export function Chip({
  selected,
  toggle = false,
  onClick,
  disabled,
  title,
  mono,
  children,
}: {
  selected: boolean;
  // For a chip that picks a value. A chip that inserts something has no pressed state, even when it
  // is tinted.
  toggle?: boolean;
  onClick: () => void;
  disabled?: boolean;
  title?: string;
  mono?: boolean;
  children: ReactNode;
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={disabled}
      title={title}
      aria-pressed={toggle ? selected : undefined}
      className={mono ? `${chipClass(selected)} font-mono` : chipClass(selected)}
    >
      {children}
    </button>
  );
}

const identity = (value: string) => value;

const fold = (value: string) => value.toLowerCase();

export interface SeparatorOption {
  value: string;
  /**
   * Shows leading and trailing whitespace with a visible character, so that no chip looks empty.
   */
  label: string;
}

export function SeparatorChips({
  value,
  onChange,
  options,
  customPlaceholder,
  ariaLabel,
}: {
  value: string;
  onChange: (value: string) => void;
  options: readonly SeparatorOption[];
  customPlaceholder?: string;
  // Names the custom input.
  ariaLabel?: string;
}) {
  const isCustom = !options.some((o) => o.value === value);

  return (
    <div>
      <div className="flex flex-wrap gap-1">
        {options.map((o) => {
          const selected = o.value === value;
          return (
            <Chip
              key={o.value || "__empty__"}
              selected={selected}
              toggle
              onClick={() => {
                onChange(o.value);
              }}
            >
              {o.label}
            </Chip>
          );
        })}
        <Chip
          selected={isCustom}
          toggle
          onClick={() => {
            if (!isCustom) onChange("");
          }}
        >
          Custom
        </Chip>
      </div>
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
      ) : null}
    </div>
  );
}

export function SegmentedReplace({
  value,
  onChange,
  stripLabel,
  replaceLabel,
  stripHelper,
  replaceHelper,
  inputPlaceholder,
  ariaLabel,
}: {
  value: string;
  onChange: (value: string) => void;
  stripLabel: string;
  replaceLabel: string;
  stripHelper?: string;
  replaceHelper?: string;
  inputPlaceholder?: string;
  // Names the replacement input.
  ariaLabel?: string;
}) {
  const inputRef = useRef<HTMLInputElement>(null);
  // Choosing Replace on an empty value has to show the input, and clearing the input must not hide
  // it. Only a value emptied from elsewhere, such as by a reset, goes back to Strip.
  const [mode, setMode] = useState(() => ({ seen: value, replace: value !== "" }));
  const current = mode.seen === value ? mode : { seen: value, replace: value !== "" };
  if (current !== mode) setMode(current);
  const replaceActive = current.replace || value !== "";

  function chooseStrip() {
    setMode({ seen: "", replace: false });
    if (value !== "") onChange("");
  }
  function chooseReplace() {
    setMode({ seen: value, replace: true });
    // The input exists only after this render.
    requestAnimationFrame(() => inputRef.current?.focus());
  }
  // `seen` tells an input the user has just cleared from a value that was emptied elsewhere.
  function edit(next: string) {
    setMode({ seen: next, replace: true });
    onChange(next);
  }

  return (
    <div>
      <div className="flex gap-1">
        <Chip selected={!replaceActive} toggle onClick={chooseStrip}>
          {stripLabel}
        </Chip>
        <Chip selected={replaceActive} toggle onClick={chooseReplace}>
          {replaceLabel}
        </Chip>
      </div>
      {replaceActive ? (
        <div className="mt-2">
          <TextInput
            value={value}
            onChange={edit}
            placeholder={inputPlaceholder}
            inputRef={inputRef}
            ariaLabel={ariaLabel}
            mono
          />
          {replaceHelper ? (
            <span className={`mt-1 block ${HELPER_CLASS}`}>{replaceHelper}</span>
          ) : null}
        </div>
      ) : null}
      {!replaceActive && stripHelper ? (
        <span className={`mt-1 block ${HELPER_CLASS}`}>{stripHelper}</span>
      ) : null}
    </div>
  );
}

/** `name` is the option's label where the stored value is an opaque id. */
function ListChip({
  name,
  mono = false,
  onMove,
  onRemove,
}: {
  name: string;
  mono?: boolean;
  /** Omitted where the order has no meaning. */
  onMove?: (dir: -1 | 1) => void;
  onRemove: () => void;
}) {
  return (
    <span className="inline-flex items-center gap-1 rounded-lg border border-border bg-card px-2 py-0.5 text-xs text-foreground">
      {onMove ? (
        <>
          <button
            type="button"
            aria-label={`Move ${name} up`}
            onClick={() => {
              onMove(-1);
            }}
            className="text-muted hover:text-foreground"
          >
            ↑
          </button>
          <button
            type="button"
            aria-label={`Move ${name} down`}
            onClick={() => {
              onMove(1);
            }}
            className="text-muted hover:text-foreground"
          >
            ↓
          </button>
        </>
      ) : null}
      <span className={mono ? "font-mono" : undefined}>{name}</span>
      <button
        type="button"
        aria-label={`Remove ${name}`}
        onClick={onRemove}
        className="text-muted hover:text-foreground"
      >
        <X className="h-3 w-3" />
      </button>
    </span>
  );
}

/** `suggestions` do not close the set: free text still commits, unless `onReject` refuses it. */
export function TagListInput({
  values,
  onChange,
  placeholder,
  ordered = false,
  normalize,
  onReject,
  onLiveChange,
  suggestions,
  ariaLabel,
}: {
  values: string[];
  onChange: (values: string[]) => void;
  placeholder?: string;
  ordered?: boolean;
  normalize?: (raw: string) => string;
  onReject?: (candidate: string) => boolean;
  onLiveChange?: (raw: string) => void;
  suggestions?: readonly string[];
  ariaLabel?: string;
}) {
  const id = useId();
  const listId = `${id}-suggestions`;
  // The rename engine reads a token without regard to case, so two spellings of a suggestion are
  // one entry. In a list of free text, case is the user's own.
  const sameEntry = suggestions === undefined ? identity : fold;
  const [query, setQuery] = useState("");
  const [focused, setFocused] = useState(false);
  // Separate from `focused`, so that Escape closes the list and leaves the caret in the field.
  const [dismissed, setDismissed] = useState(false);
  const [active, setActive] = useState(-1);

  function clearInput() {
    setQuery("");
    setActive(-1);
    onLiveChange?.("");
  }

  function add(candidate: string) {
    const taken = values.some((existing) => sameEntry(existing) === sameEntry(candidate));
    if (!taken) onChange([...values, candidate]);
    clearInput();
  }

  function addCurrent() {
    const v = (normalize ? normalize(query) : query).trim();
    // Refused text stays in the field for the user to correct.
    if (v.length === 0) return;
    if (onReject?.(v)) return;
    add(v);
  }

  function commit(option: string) {
    add(option);
  }

  const offered = suggestions ? suggestionOptions(suggestions, values, query, sameEntry) : [];
  const listOpen = suggestions !== undefined && focused && !dismissed && offered.length > 0;
  const activeId =
    listOpen && active >= 0 && active < offered.length ? `${listId}-${active}` : undefined;

  const { move, remove } = listEditors(values, onChange);

  return (
    <div>
      {values.length > 0 ? (
        <div className="mb-1 flex flex-wrap gap-1">
          {values.map((v, i) => (
            <ListChip
              key={`${v}-${i}`}
              name={v}
              mono
              onMove={
                ordered
                  ? (dir) => {
                      move(i, dir);
                    }
                  : undefined
              }
              onRemove={() => {
                remove(i);
              }}
            />
          ))}
        </div>
      ) : null}
      <div className="relative">
        <input
          id={id}
          type="text"
          value={query}
          placeholder={placeholder}
          className={INPUT_CLASS}
          aria-label={ariaLabel}
          role={suggestions ? "combobox" : undefined}
          aria-autocomplete={suggestions ? "list" : undefined}
          aria-expanded={suggestions ? listOpen : undefined}
          aria-controls={suggestions ? listId : undefined}
          aria-activedescendant={activeId}
          onChange={(e) => {
            setQuery(e.target.value);
            setActive(-1);
            setDismissed(false);
            onLiveChange?.(e.target.value);
          }}
          onFocus={() => {
            setFocused(true);
            setDismissed(false);
          }}
          onKeyDown={(e) => {
            if (listOpen && (e.key === "ArrowDown" || e.key === "ArrowUp")) {
              e.preventDefault();
              setActive(nextActiveIndex(active, offered.length, e.key === "ArrowDown" ? 1 : -1));
              return;
            }
            if (e.key === "Escape" && listOpen) {
              e.preventDefault();
              setDismissed(true);
              return;
            }
            if (e.key === "Enter") {
              e.preventDefault();
              const chosen = listOpen && active >= 0 ? offered[active] : undefined;
              if (chosen === undefined) addCurrent();
              else commit(chosen);
            }
          }}
          onBlur={() => {
            setFocused(false);
            addCurrent();
          }}
        />
        {listOpen ? (
          <ul
            id={listId}
            role="listbox"
            className="absolute left-0 right-0 top-full z-20 mt-1 max-h-48 list-none overflow-auto rounded-xl border border-border bg-card py-1 shadow-lg"
            // Blur commits the typed text, so without this a click on an option would add both.
            onMouseDown={(e) => {
              e.preventDefault();
            }}
          >
            {offered.map((option, i) => (
              // The input has the combobox role and handles the keys. An option never has the
              // focus.
              <li // NOSONAR
                key={option}
                id={`${listId}-${i}`}
                role="option"
                aria-selected={i === active}
                onClick={() => {
                  commit(option);
                }}
                className={
                  i === active
                    ? "cursor-pointer px-3 py-1 font-mono text-sm text-foreground bg-card-hover"
                    : "cursor-pointer px-3 py-1 font-mono text-sm text-foreground hover:bg-card-hover"
                }
              >
                {option}
              </li>
            ))}
          </ul>
        ) : null}
      </div>
    </div>
  );
}

/**
 * Stores the values in the order of `options`. A stored value that is not one of them stays, as an
 * extra chip that the user can remove.
 */
export function ChipMultiSelect({
  options,
  values,
  onChange,
}: {
  options: readonly ValueOption[];
  values: string[];
  onChange: (values: string[]) => void;
}) {
  const optionValues = new Set(options.map((o) => o.value));
  const extras = values.filter((v) => !optionValues.has(v));

  function toggle(value: string) {
    const has = values.includes(value);
    const known = options
      .map((o) => o.value)
      .filter((v) => (v === value ? !has : values.includes(v)));
    onChange([...known, ...extras]);
  }

  function removeExtra(value: string) {
    onChange(values.filter((v) => v !== value));
  }

  return (
    <div className="flex flex-wrap gap-1">
      {options.map((o) => {
        const selected = values.includes(o.value);
        return (
          <Chip
            key={o.value}
            selected={selected}
            toggle
            onClick={() => {
              toggle(o.value);
            }}
          >
            {o.label}
          </Chip>
        );
      })}
      {extras.map((v) => (
        <button
          key={`extra:${v}`}
          type="button"
          onClick={() => {
            removeExtra(v);
          }}
          className={`${chipClass(true)} inline-flex items-center gap-1`}
          title="Not a recognized value - click to remove"
        >
          {v}
          <X className="h-3 w-3" />
        </button>
      ))}
    </div>
  );
}

export function OrderedPickToAdd({
  options,
  values,
  onChange,
  addPrompt,
  ariaLabel,
}: {
  options: readonly ValueOption[];
  values: string[];
  onChange: (values: string[]) => void;
  addPrompt: string;
  // Names the select.
  ariaLabel?: string;
}) {
  const labelOf = (value: string) => options.find((o) => o.value === value)?.label ?? value;
  const offerable = availableOptions(options, values);

  const { move, remove } = listEditors(values, onChange);

  return (
    <div>
      {values.length > 0 ? (
        <div className="mb-1 flex flex-wrap gap-1">
          {values.map((v, i) => (
            <ListChip
              key={v}
              name={labelOf(v)}
              onMove={(dir) => {
                move(i, dir);
              }}
              onRemove={() => {
                remove(i);
              }}
            />
          ))}
        </div>
      ) : null}
      {offerable.length > 0 ? (
        <select
          // Always empty, so the select returns to its prompt after each add.
          value=""
          aria-label={ariaLabel}
          onChange={(e) => {
            const v = e.target.value;
            if (v !== "") onChange([...values, v]);
          }}
          className={INPUT_CLASS}
        >
          <option value="">{addPrompt}</option>
          {offerable.map((o) => (
            <option key={o.value} value={o.value}>
              {o.label}
            </option>
          ))}
        </select>
      ) : null}
    </div>
  );
}
