import { expect, test } from "vitest";

import { stuckDownload } from "../../common/lib/testAnswers";
import { mergeRows } from "./stuckRows";

const row = (downloadId: string, name = downloadId) => stuckDownload({ downloadId, name });
const ids = (rows: readonly { downloadId: string }[]) => rows.map(({ downloadId }) => downloadId);

test("a row keeps its place after its download left the list, and a new one comes last", () => {
  const rows = mergeRows([row("a"), row("b"), row("c")], [row("c"), row("d")]);

  expect(ids(rows)).toEqual(["a", "b", "c", "d"]);
});

test("a row that is still listed keeps its place and shows what was read last", () => {
  const rows = mergeRows([row("a"), row("b")], [row("b"), row("a", "renamed")]);

  expect(rows.map(({ name }) => name)).toEqual(["renamed", "b"]);
});
