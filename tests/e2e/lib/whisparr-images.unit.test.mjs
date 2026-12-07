// Pins the shape of the declared image reference. It touches no network and no container: what it
// guards is the DECLARATION, so a tag or a typo goes red here rather than at whichever container
// boot first pulls the wrong build.
import { test } from "node:test";
import assert from "node:assert/strict";
import { WHISPARR_IMAGE } from "./whisparr-images.mjs";

// Transcribed by hand from the reference form the registry publishes, never composed from the module
// under test: an expectation derived from its own subject agrees with it forever and reports nothing.
const DIGEST_REFERENCE = /^ghcr\.io\/whisparr\/whisparr@sha256:[0-9a-f]{64}$/;

test("the image is pinned by digest", () => {
  assert.match(WHISPARR_IMAGE, DIGEST_REFERENCE);
});
