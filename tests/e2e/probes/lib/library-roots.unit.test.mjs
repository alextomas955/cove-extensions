import { test } from "node:test";
import assert from "node:assert/strict";
import { libraryRootsContaining } from "./library-roots.mjs";

const HOST_ROOTS = ["/data", "/data2"];

test("a path under a root is contained by that root alone", () => {
  assert.deepEqual(libraryRootsContaining("/data/whisparr/scene.mp4", HOST_ROOTS), ["/data"]);
});

test("a path equal to a root is contained by it", () => {
  assert.deepEqual(libraryRootsContaining("/data", HOST_ROOTS), ["/data"]);
});

test("a path under no root is contained by nothing", () => {
  assert.deepEqual(libraryRootsContaining("/media/whisparr", HOST_ROOTS), []);
});

test("a path under nested roots is contained by every one of them", () => {
  assert.deepEqual(libraryRootsContaining("/data/inner/scene.mp4", ["/data", "/data/inner"]), [
    "/data",
    "/data/inner",
  ]);
});

test("a root does not contain a sibling whose name merely extends its own", () => {
  assert.deepEqual(libraryRootsContaining("/data22/scene.mp4", HOST_ROOTS), []);
});

test("a root is matched however many trailing slashes it was declared with", () => {
  assert.deepEqual(libraryRootsContaining("/data/scene.mp4", ["/data///"]), ["/data///"]);
  assert.deepEqual(libraryRootsContaining("/data", ["/data/"]), ["/data/"]);
  assert.deepEqual(libraryRootsContaining("/data22/scene.mp4", ["/data//"]), []);
});

const WHISPARR_ROOT = "/whisparr-media";
const NESTED_COVE_ROOT = "/data/nested";

test("the root an instance reports for itself is contained by no Cove root", () => {
  assert.deepEqual(libraryRootsContaining(`${WHISPARR_ROOT}/scene.mp4`, HOST_ROOTS), []);
});

test("a nested Cove root is itself contained by the root it sits inside", () => {
  assert.deepEqual(libraryRootsContaining(NESTED_COVE_ROOT, [...HOST_ROOTS, NESTED_COVE_ROOT]), [
    "/data",
    NESTED_COVE_ROOT,
  ]);
});

test("one tail placed under both a root and its nested root is contained by each", () => {
  const roots = [...HOST_ROOTS, NESTED_COVE_ROOT];

  assert.deepEqual(libraryRootsContaining("/data/scene.mp4", roots), ["/data"]);
  assert.deepEqual(libraryRootsContaining(`${NESTED_COVE_ROOT}/scene.mp4`, roots), [
    "/data",
    NESTED_COVE_ROOT,
  ]);
});
