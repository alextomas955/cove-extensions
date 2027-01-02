import type { ReactNode } from "react";
import { useId, useState } from "react";
import { hashKey } from "@tanstack/react-query";
import { ChevronDown, ChevronUp, X } from "lucide-react";

import { Button, StatusText, SUBTITLE_CLASS } from "@cove-extensions/ui-shared";

import { IconButton } from "./IconButton";

/**
 * On a phone the key and the remove button share the first line, and the fields take the whole
 * width below them. From `sm` up the row is a flex row, which ignores the grid styles.
 */
const ROW_CLASS = "grid gap-2 rounded-xl border border-border bg-card p-3 sm:flex";
const ROW_COLUMNS = { gridTemplateColumns: "minmax(0, 1fr) auto" } as const;
const FIRST_LINE = { gridArea: "1 / 1" } as const;
const FIRST_LINE_END = { gridArea: "1 / 2" } as const;
const BELOW = { gridArea: "2 / 1 / auto / -1" } as const;

const ADD_BUTTON_CLASS = "w-full justify-center sm:w-auto";

interface RowIdentity {
  source: readonly unknown[];
  keys: number[];
  nextKey: number;
}

/**
 * `from` continues the counter. A key that the old list still uses would hand that row's DOM node
 * to another row.
 */
function seedRowIdentity(rows: readonly unknown[], from: number): RowIdentity {
  return { source: rows, keys: rows.map((_, i) => from + i), nextKey: from + rows.length };
}

/** By content, because a save returns equal rows as new objects, with their keys in any order. */
function sameRow(a: unknown, b: unknown): boolean {
  return a === b || hashKey([a]) === hashKey([b]);
}

/**
 * Compares the rows and not the array, because a caller can build a new array around the same rows
 * on every render.
 */
function rowIdentityFor(identity: RowIdentity, rows: readonly unknown[]): RowIdentity {
  if (identity.source === rows) return identity;
  const same =
    identity.source.length === rows.length &&
    rows.every((row, i) => sameRow(identity.source[i], row));
  return same ? { ...identity, source: rows } : seedRowIdentity(rows, identity.nextKey);
}

/**
 * The array given to `onChange` must come back as `rows`. A list of other rows gets new keys, and
 * with them new DOM nodes.
 */
export function ObjectArrayEditor<T>({
  rows,
  onChange,
  makeRow,
  renderRow,
  addLabel,
  ordered = false,
}: Readonly<{
  rows: T[];
  onChange: (rows: T[]) => void;
  makeRow: () => T;
  renderRow: (row: T, index: number, update: (patch: Partial<T>) => void) => ReactNode;
  addLabel: string;
  ordered?: boolean;
}>) {
  // A row has no id, and an edit rebuilds its object, so neither the index nor the object is a
  // stable key. Reconciled during render, because an effect would first draw the new list with the
  // old keys.
  const [identity, setIdentity] = useState(() => seedRowIdentity(rows, 0));
  const current = rowIdentityFor(identity, rows);
  if (current !== identity) setIdentity(current);

  function commit(next: T[], keys: number[], nextKey: number) {
    setIdentity({ source: next, keys, nextKey });
    onChange(next);
  }

  function update(i: number, patch: Partial<T>) {
    commit(
      rows.map((row, idx) => (idx === i ? { ...row, ...patch } : row)),
      current.keys,
      current.nextKey,
    );
  }

  function remove(i: number) {
    commit(
      rows.filter((_, idx) => idx !== i),
      current.keys.filter((_, idx) => idx !== i),
      current.nextKey,
    );
  }

  function move(i: number, dir: -1 | 1) {
    const j = i + dir;
    if (j < 0 || j >= rows.length) return;
    const next = [...rows];
    [next[i], next[j]] = [next[j], next[i]];
    const keys = [...current.keys];
    [keys[i], keys[j]] = [keys[j], keys[i]];
    commit(next, keys, current.nextKey);
  }

  function add() {
    commit([...rows, makeRow()], [...current.keys, current.nextKey], current.nextKey + 1);
  }

  return (
    <div className="space-y-2">
      {rows.map((row, i) => (
        <div key={current.keys[i]} className={`items-start ${ROW_CLASS}`} style={ROW_COLUMNS}>
          <div className="min-w-0 flex-1 space-y-2" style={ordered ? BELOW : FIRST_LINE}>
            {renderRow(row, i, (patch) => update(i, patch))}
          </div>
          {ordered ? (
            <span className="flex justify-self-start sm:block" style={FIRST_LINE}>
              <IconButton label={`Move row ${i + 1} up`} onClick={() => move(i, -1)}>
                <ChevronUp className="h-4 w-4" />
              </IconButton>
              <IconButton label={`Move row ${i + 1} down`} onClick={() => move(i, 1)}>
                <ChevronDown className="h-4 w-4" />
              </IconButton>
            </span>
          ) : null}
          <IconButton
            style={FIRST_LINE_END}
            label={`Remove row ${i + 1}`}
            onClick={() => remove(i)}
          >
            <X className="h-4 w-4" />
          </IconButton>
        </div>
      ))}
      <Button variant="ghost" className={ADD_BUTTON_CLASS} onClick={add}>
        {addLabel}
      </Button>
    </div>
  );
}

/** Refuses a key that is already there, so an add never overwrites a value. */
export function KeyValueMapEditor<TValue>({
  map,
  onChange,
  emptyValue,
  renderKey,
  renderValue,
  renderKeyLabel,
  addLabel,
}: Readonly<{
  map: Record<string, TValue>;
  onChange: (map: Record<string, TValue>) => void;
  emptyValue: TValue;
  renderKey: (
    draftKey: string,
    setDraftKey: (key: string) => void,
    existingKeys: readonly string[],
  ) => ReactNode;
  renderValue: (value: TValue, setValue: (value: TValue) => void) => ReactNode;
  // For a key that is an opaque id. A null result falls back to the raw key, so that the user can
  // still tell the rows apart.
  renderKeyLabel?: (key: string) => ReactNode;
  addLabel: string;
}>) {
  const id = useId();
  const [draftKey, setDraftKey] = useState("");
  // Undefined until the user edits it, because `emptyValue` can change after the first render.
  const [draftValue, setDraftValue] = useState<TValue | undefined>(undefined);
  const pendingValue = draftValue ?? emptyValue;
  const entries = Object.entries(map);
  const keys = entries.map(([key]) => key);

  function setValue(key: string, value: TValue) {
    onChange({ ...map, [key]: value });
  }

  function remove(key: string) {
    onChange(Object.fromEntries(Object.entries(map).filter(([k]) => k !== key)));
  }

  function add() {
    const k = draftKey.trim();
    if (k.length === 0 || k in map) return;
    onChange({ ...map, [k]: pendingValue });
    setDraftKey("");
    setDraftValue(undefined);
  }

  const duplicate = draftKey.trim().length > 0 && draftKey.trim() in map;

  return (
    <div className="space-y-2">
      {entries.map(([key, value]) => (
        <div key={key} className={`items-center ${ROW_CLASS}`} style={ROW_COLUMNS}>
          <span
            id={`${id}-${key}`}
            className={`min-w-0 max-w-xs flex-1 break-words ${SUBTITLE_CLASS}`}
            style={FIRST_LINE}
          >
            {renderKeyLabel?.(key) ?? key}
          </span>
          <span className="min-w-0 flex-1" style={BELOW}>
            {renderValue(value, (v) => setValue(key, v))}
          </span>
          <IconButton
            style={FIRST_LINE_END}
            label="Remove the rule for"
            labelEndId={`${id}-${key}`}
            onClick={() => remove(key)}
          >
            <X className="h-4 w-4" />
          </IconButton>
        </div>
      ))}
      {/* Named after its button, to tell its controls from the first row's. */}
      <fieldset aria-label={addLabel} className={`min-w-0 items-start ${ROW_CLASS}`}>
        <span className="min-w-0 max-w-xs flex-1">{renderKey(draftKey, setDraftKey, keys)}</span>
        <span className="min-w-0 flex-1">{renderValue(pendingValue, setDraftValue)}</span>
        {/* As wide as a row's remove button, so that the columns line up. */}
        <span className="hidden w-4 shrink-0 sm:block" />
      </fieldset>
      <Button
        className={ADD_BUTTON_CLASS}
        onClick={add}
        disabled={draftKey.trim().length === 0 || duplicate}
      >
        {addLabel}
      </Button>
      {duplicate ? <StatusText kind="error">That key already has a value.</StatusText> : null}
    </div>
  );
}
