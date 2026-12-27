/** The hints under an input that takes a path or a path pattern. */
import { StatusText } from "@cove-extensions/ui-shared";

import { isAbsolutePathShape, isRegexValid } from "../lib/primitivesLogic";

/**
 * Inline regex-validity message. Presentational only: the consuming row decides whether to block on
 * it. The verdict is a JS parse, not .NET parity, so a clean result is no promise that the server
 * will accept the pattern.
 */
export function RegexValidity({
  pattern,
  isRegex,
}: Readonly<{ pattern: string; isRegex: boolean }>) {
  if (!isRegex) return null;
  const result = isRegexValid(pattern);
  if (result.valid) return null;
  return <StatusText kind="error">Invalid pattern: {result.message}</StatusText>;
}

/**
 * Advisory hint that a field meant to hold a relative folder template was given something shaped
 * like an absolute path. Never blocking: such a value renders as ordinary folder names under
 * whichever root the field's owner chose, which is confined but rarely what the author meant.
 *
 * `message` is the remedy, and it is the caller's because only the caller knows what it is.
 */
export function PathShapeHint({ value, message }: Readonly<{ value: string; message: string }>) {
  if (value.trim().length === 0) return null;
  if (!isAbsolutePathShape(value)) return null;
  return <StatusText kind="warning">{message}</StatusText>;
}
