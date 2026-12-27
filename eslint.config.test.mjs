import { test } from "node:test";
import assert from "node:assert/strict";
import { Linter } from "eslint";
import config from "./eslint.config.mjs";

const { rules } = config.find((block) => block.rules?.["no-restricted-syntax"]);

function isRefused(className) {
  const code = `export const className = ${JSON.stringify(className)};`;
  const messages = new Linter().verify(code, {
    rules: { "no-restricted-syntax": rules["no-restricted-syntax"] },
  });
  assert.deepEqual(
    messages.filter((message) => message.ruleId !== "no-restricted-syntax"),
    [],
  );
  return messages.length > 0;
}

test("an arbitrary-value class is refused, with or without a variant or a leading hyphen", () => {
  for (const className of ["w-[3px]", "-mt-[3px]", "hover:-mt-[3px]", "flex -mt-[3px]"]) {
    assert.equal(isRefused(className), true, className);
  }
});

test("a standard class and an arbitrary-value class that Cove uses are allowed", () => {
  for (const className of [
    "-mt-1",
    "text-[10px]",
    "text-[11px]",
    "min-h-[2.375rem]",
    "min-h-[1.875rem]",
    "shadow-[0_12px_30px_-20px_rgba(0,0,0,0.7)]",
  ]) {
    assert.equal(isRefused(className), false, className);
  }
});
