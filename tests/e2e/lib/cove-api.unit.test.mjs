// A green end-to-end run never takes a reader's refusal path, so it is covered here.
import assert from "node:assert/strict";
import { test } from "node:test";

import { hostJobs } from "./cove-api.mjs";

test("hostJobs refuses a well-formed body that carries a refusing status", async () => {
  const refusing = { get: async () => ({ status: 503, text: "[]", json: [] }) };
  await assert.rejects(
    () => hostJobs(refusing),
    (error) => {
      assert.ok(error.message.includes("GET /api/jobs: []"), error.message);
      assert.match(error.message, /503/);
      return true;
    },
  );
});
