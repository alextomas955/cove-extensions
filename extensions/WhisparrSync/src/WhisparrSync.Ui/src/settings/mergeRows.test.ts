import { expect, test } from "vitest";

import { mergeRows } from "./mergeRows";

interface Row {
  readonly key: string;
  readonly name: string;
}

const row = (key: string, name = key): Row => ({ key, name });
const merge = (shown: readonly Row[], read: readonly Row[]) =>
  mergeRows(shown, read, ({ key }) => key).map(({ name }) => name);

test("a row keeps its place after it left the list, and a new one comes last", () => {
  expect(merge([row("a"), row("b"), row("c")], [row("c"), row("d")])).toEqual(["a", "b", "c", "d"]);
});

test("a row that is still listed keeps its place and shows what was read last", () => {
  expect(merge([row("a"), row("b")], [row("b"), row("a", "renamed")])).toEqual(["renamed", "b"]);
});
