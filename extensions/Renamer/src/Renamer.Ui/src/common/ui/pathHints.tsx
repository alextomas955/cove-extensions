import { StatusText } from "@cove-extensions/ui-shared";

import { isAbsolutePathShape, isRegexValid } from "../lib/primitivesLogic";

/** A valid result does not promise that the server accepts the pattern. */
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
 * For a field that takes a relative folder. An absolute path there becomes ordinary folder names
 * under the chosen root.
 */
export function PathShapeHint({ value, message }: Readonly<{ value: string; message: string }>) {
  if (value.trim().length === 0) return null;
  if (!isAbsolutePathShape(value)) return null;
  return <StatusText kind="warning">{message}</StatusText>;
}
