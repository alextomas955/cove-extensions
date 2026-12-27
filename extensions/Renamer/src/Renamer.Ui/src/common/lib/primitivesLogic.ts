interface RegexValidity {
  valid: boolean;
  message?: string;
}

function filterByText<T>(query: string, items: readonly T[], label: (item: T) => string): T[] {
  const q = query.trim().toLowerCase();
  if (q.length === 0) return [...items];
  return items.filter((item) => label(item).toLowerCase().includes(q));
}

/**
 * The rename engine compiles the pattern as a .NET regex, and this parses it as a JavaScript one,
 * so neither answer is final. An empty pattern is valid: a rule with one does nothing.
 */
export function isRegexValid(pattern: string): RegexValidity {
  if (pattern.length === 0) return { valid: true };
  try {
    new RegExp(pattern);
    return { valid: true };
  } catch (err) {
    return { valid: false, message: err instanceof Error ? err.message : String(err) };
  }
}

/**
 * Matches a drive letter or a leading slash. A blank value answers true, so that an empty field
 * gets no hint.
 */
export function isAbsolutePathShape(value: string): boolean {
  const trimmed = value.trim();
  if (trimmed.length === 0) return true;
  return /^[A-Za-z]:[\\/]/.test(trimmed) || /^[\\/]/.test(trimmed);
}

const PRIMARY_MEDIA_EXTENSIONS: ReadonlySet<string> = new Set([
  "mp4",
  "mkv",
  "avi",
  "mov",
  "wmv",
  "jpg",
  "jpeg",
  "png",
  "gif",
  "webp",
  "mp3",
  "flac",
  "wav",
  "m4a",
]);

/** Takes a value already in lower case and without its dot. Null means that it looks right. */
export function extensionShapeAdvisory(value: string): string | null {
  if (value.length === 0) return null;
  if (!/^[a-z0-9]+$/.test(value)) {
    return "Extensions are letters and numbers only, like srt or nfo.";
  }
  if (PRIMARY_MEDIA_EXTENSIONS.has(value)) {
    return "This looks like a primary media extension, not a sidecar.";
  }
  return null;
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
