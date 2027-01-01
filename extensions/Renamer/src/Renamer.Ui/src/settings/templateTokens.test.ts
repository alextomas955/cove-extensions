import { test } from "vitest";
import assert from "node:assert/strict";

import { templatesOf, templateUsesToken } from "./templateTokens";
import { someOptions } from "./testOptions";

test.each([
  [
    "a $$ pair is a literal $, and a name after it is still a token",
    "performers",
    "$$performers",
    true,
  ],
  ["a $$ pair followed by a space starts no token", "performers", "$$ performers", false],
  ["the token argument matches without regard to case", "PERFORMERS", "$performers", true],
  ["the template text matches without regard to case", "performers", "$PERFORMERS", true],
  ["a longer name in the template is not the shorter token", "date", "$dateFoo", false],
  ["an empty template uses no token", "tags", "", false],
  ["$studio in the template leaves $studioCode unused", "studioCode", "$studio", false],
  ["$studioCode in the template leaves $studio unused", "studio", "$studioCode", false],
])("%s", (_name, token, template, expected) =>
  assert.equal(templateUsesToken(token, [template]), expected),
);

const to = (template: string) => ({ root: "", template });

const everyTemplate = () => ({
  ...someOptions(),
  filenameTemplate: "filename",
  folderTemplate: "default",
  kinds: { video: { enabled: true, destination: to("kind") } },
  unorganizedDestination: to("unorganized"),
  tagDestinations: { "1": to("tag") },
  studioDestinations: { "2": to("studio") },
  pathDestinations: [{ pattern: "/in", isRegex: false, dest: to("path") }],
});

test("every setting that holds a template counts as one that uses its tokens", () => {
  assert.deepEqual(templatesOf(everyTemplate()), [
    "filename",
    "default",
    "kind",
    "unorganized",
    "tag",
    "studio",
    "path",
  ]);
});

test("a switched-off rule group and an excluded kind use no token", () => {
  const options = {
    ...everyTemplate(),
    kinds: { video: { enabled: false, destination: to("kind") } },
    routeByTag: false,
    routeByStudio: false,
    routeByPath: false,
  };

  assert.deepEqual(templatesOf(options), ["filename", "default", "unorganized"]);
});
