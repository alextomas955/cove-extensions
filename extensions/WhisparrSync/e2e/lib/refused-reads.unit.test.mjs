// A green end-to-end run never takes a reader's refusal path, so it is covered here. `ownedFileRows`
// stands for every reader of the instance that goes through `instanceRead`.
import assert from "node:assert/strict";
import { test } from "node:test";

import { commandsNamed, ownedFileRows, whisparrEntity } from "./whisparr-instance.mjs";

// Each body has the shape its reader asks for, so only the status can tell it from an answer.
const READERS = [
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

test("commandsNamed asks again after a 500, and refuses another status", async () => {
  const listed = [{ name: "RescanMovie", id: 7 }];
  const answers = [
    { status: 500, text: "", json: null },
    { status: 200, text: "", json: listed },
    { status: 503, text: "[]", json: [] },
  ];
  const api = { get: async () => answers.shift() };
  assert.deepEqual(await commandsNamed(api, "RescanMovie"), [7]);
  await assert.rejects(() => commandsNamed(api, "RescanMovie"), /503/);
});
