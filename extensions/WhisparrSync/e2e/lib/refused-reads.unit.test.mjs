// A green end-to-end run never takes a reader's refusal path, so it is covered here. `ownedFileRows`
// stands for every reader of the instance that goes through `instanceRead`.
import assert from "node:assert/strict";
import { test } from "node:test";

import { hostJobs } from "./job-steps.mjs";
import { ownedFileRows, whisparrEntity } from "./whisparr-instance.mjs";

// Each body has the shape its reader asks for, so only the status can tell it from an answer.
const READERS = [
  { name: "hostJobs", read: hostJobs, route: "/api/jobs" },
  { name: "ownedFileRows", read: ownedFileRows, route: "/api/v5/moviefile" },
  {
    // Null says the instance holds no such entity, which a refusal does not establish.
    name: "whisparrEntity",
    read: (api) => whisparrEntity(api, "studio", "held"),
    route: "/api/v5/studio/held",
  },
];

for (const { name, read, route } of READERS) {
  test(`${name} refuses a well-formed body that carries a refusing status`, async () => {
    const refusing = { get: async () => ({ status: 503, text: "[]", json: [] }) };
    await assert.rejects(
      () => read(refusing),
      (error) => {
        assert.ok(error.message.includes(route), error.message);
        assert.match(error.message, /503/);
        assert.ok(error.message.includes("[]"), error.message);
        return true;
      },
    );
  });
}
