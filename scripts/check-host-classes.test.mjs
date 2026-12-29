import { test } from "node:test";
import assert from "node:assert/strict";
import { findUnstyledClasses } from "./check-host-classes.mjs";

// What Cove's source uses, and what Tailwind has a style for. A name with another first part, such as
// `card-hook`, does not have the form of a Tailwind class.
const USED = ["flex", "w-4", "text-[10px]", "text-muted", "text-unknown", "card-hook", "table"];
const STYLED = [
  "flex",
  "w-4",
  "w-[3px]",
  "text-[10px]",
  "text-muted",
  "lg:w-4",
  "lowercase",
  "table",
];
const tailwind = {
  uses: (name) => USED.includes(name),
  hasForm: (name) => STYLED.includes(name) || /^(?:lg:)?(?:w|text)-/.test(name),
  hasStyle: (name) => STYLED.includes(name),
};
const unstyled = (source) => findUnstyledClasses(source, tailwind).map(({ name }) => name);

test("a class that Cove does not use is found in a className and in a constant, with its line", () => {
  assert.deepEqual(
    findUnstyledClasses(
      'const BOX = "flex lg:w-4";\nconst view = <i\n  className="flex w-[3px]" />;\n',
      tailwind,
    ),
    [
      { name: "lg:w-4", line: 1 },
      { name: "w-[3px]", line: 3 },
    ],
  );
  assert.deepEqual(unstyled("const view = <i className={`flex ${size} w-[3px]`} />;"), ["w-[3px]"]);
});

test("a color that Tailwind does not know is found in a class list, also when Cove's source has the name", () => {
  for (const source of [
    'const view = <i className="text-unknown" />;',
    'const view = <Row iconClassName="text-unknown" />;',
    'const BOX = "flex text-unknown";',
    "const box = `flex text-unknown ${size}`;",
  ]) {
    assert.deepEqual(unstyled(source), ["text-unknown"], source);
  }
});

test("a class that Cove uses, and a name that is not a Tailwind class, are allowed", () => {
  assert.deepEqual(
    unstyled('const view = <i className="flex text-[10px] card-hook my-hook" />;'),
    [],
  );
});

test("text that is no class is not reported", () => {
  for (const source of [
    'const label = "lowercase";',
    'const kind = "text-only";',
    'const hint = "Show the text-only files in this table";',
    "const width = <i className={`w-${size}`} />;",
    "// Cove has no `w-[3px]`.",
  ]) {
    assert.deepEqual(unstyled(source), [], source);
  }
});
