import { test } from "vitest";
import assert from "node:assert/strict";

import { extensionShapeAdvisory, isAbsolutePathShape, isRegexValid } from "./valueShapes";

test("a well-formed pattern is valid", () =>
  assert.deepEqual(isRegexValid("^C:/in/.*$"), { valid: true }));

test("an empty pattern is valid (an empty rule pattern is a no-op)", () =>
  assert.deepEqual(isRegexValid(""), { valid: true }));

test("a malformed pattern is invalid and carries a non-empty message", () => {
  const result = isRegexValid("(unclosed");
  assert.equal(result.valid, false);
  assert.ok(typeof result.message === "string" && result.message.length > 0);
});

test.each([
  ["a Windows drive-letter path looks absolute", "C:\\Users\\x", true],
  ["a drive-letter path in the other slash style looks absolute", "D:/media", true],
  ["a POSIX leading-slash path looks absolute", "/mnt/media", true],
  ["a UNC path looks absolute", "\\\\server\\share", true],
  ["a relative path does not look absolute", "relative/path", false],
  ["a bare name does not look absolute", "media", false],
  ["a blank value is never flagged as implausible", "", true],
  ["a whitespace-only value is never flagged as implausible", "   ", true],
] as const)("%s", (_name, value, absolute) => assert.equal(isAbsolutePathShape(value), absolute));

const SHAPE_ADVISORY = "Extensions are letters and numbers only, like srt or nfo.";
const PRIMARY_MEDIA_ADVISORY = "This looks like a primary media extension, not a sidecar.";

test.each([
  ["a bare lowercase alphanumeric extension has no advisory", "srt", null],
  ["another bare extension has no advisory either", "nfo", null],
  ["an extension carrying a space is rejected with the shape message", "sr t", SHAPE_ADVISORY],
  ["an extension carrying punctuation is rejected the same way", "srt!!", SHAPE_ADVISORY],
  ["a primary video extension is called out as one", "mp4", PRIMARY_MEDIA_ADVISORY],
  ["a primary image extension is called out as one", "jpg", PRIMARY_MEDIA_ADVISORY],
  ["an empty extension value has no advisory", "", null],
] as const)("%s", (_name, value, advisory) =>
  assert.equal(extensionShapeAdvisory(value), advisory),
);
