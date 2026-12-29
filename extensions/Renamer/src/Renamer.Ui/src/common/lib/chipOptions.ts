function filterByText<T>(query: string, items: readonly T[], label: (item: T) => string): T[] {
  const q = query.trim().toLowerCase();
  if (q.length === 0) return [...items];
  return items.filter((item) => label(item).toLowerCase().includes(q));
}

/** An out-of-range move does nothing. */
export function listEditors<T>(
  values: readonly T[],
  onChange: (next: T[]) => void,
): { move: (i: number, dir: -1 | 1) => void; remove: (i: number) => void } {
  return {
    move(i, dir) {
      const j = i + dir;
      if (j < 0 || j >= values.length) return;
      const next = [...values];
      [next[i], next[j]] = [next[j], next[i]];
      onChange(next);
    },
    remove(i) {
      onChange(values.filter((_, idx) => idx !== i));
    },
  };
}

export interface ValueOption {
  value: string;
  label: string;
}

/**
 * Exact match: the values are ids and enum names, so two that differ only in case are two values.
 */
export function availableOptions(
  options: readonly ValueOption[],
  picked: readonly string[],
): ValueOption[] {
  const taken = new Set(picked);
  return options.filter((o) => !taken.has(o.value));
}

/**
 * `key` decides when two values are the same, for values that are read without regard to case. The
 * result keeps the original spelling and order of `suggestions`.
 */
export function suggestionOptions(
  suggestions: readonly string[],
  picked: readonly string[],
  query: string,
  key: (value: string) => string = (value) => value,
): string[] {
  const taken = new Set(picked.map(key));
  const remaining = suggestions.filter((suggestion) => !taken.has(key(suggestion)));
  return filterByText(query, remaining, (option) => option);
}

/**
 * `-1` means no selection, and Enter then commits the typed text. The list shrinks while the user
 * types, so `current` can point past its end.
 */
export function nextActiveIndex(current: number, count: number, direction: 1 | -1): number {
  if (count <= 0) return -1;
  if (current < 0 || current >= count) return direction === 1 ? 0 : count - 1;
  return (current + direction + count) % count;
}
