interface RegexValidity {
  valid: boolean;
  message?: string;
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
