// A green end-to-end run never takes an instance reader's refusal path, so it is covered here.
import assert from "node:assert/strict";
import { test } from "node:test";

import { hostJobs } from "./steps.mjs";
import {
  changeMediaManagement,
  declaredSceneIdentifier,
  entryPath,
  historyRows,
  instanceState,
  ownedEntryHoldsFile,
  ownedFileRows,
  whisparrAcquisitionSurface,
  whisparrActivity,
} from "./whisparr-sync-fixtures.mjs";

// Each body has the shape its reader asks for, so only the status can tell it from an answer.
const READERS = [
  { name: "whisparrActivity", read: whisparrActivity, route: "/api/v5/command", body: [] },
  {
    name: "whisparrAcquisitionSurface",
    read: whisparrAcquisitionSurface,
    route: "/api/v5/indexer",
    body: [],
  },
  {
    name: "changeMediaManagement",
    read: (api) => changeMediaManagement(api, {}),
    route: "/api/v5/config/mediamanagement",
    body: {},
  },
  {
    name: "ownedFileRows",
    read: (api) => ownedFileRows(api, 7),
    route: "/api/v5/moviefile?movieId=7",
    body: [],
  },
  {
    name: "entryPath",
    read: (api) => entryPath(api, 7),
    route: "/api/v5/movie/7",
    body: { path: "/media/scene" },
  },
  {
    name: "ownedEntryHoldsFile",
    read: (api) => ownedEntryHoldsFile(api, 7),
    route: "/api/v5/movie/7",
    body: { sizeOnDisk: 0 },
  },
  {
    name: "declaredSceneIdentifier",
    read: declaredSceneIdentifier,
    route: "/api/v5/movie",
    body: [{ stashId: "a-scene" }],
  },
  {
    name: "historyRows",
    read: historyRows,
    route: "/api/v5/history",
    body: { records: [], totalRecords: 0 },
  },
  { name: "instanceState", read: instanceState, route: "/api/v5/notification", body: [] },
  { name: "hostJobs", read: hostJobs, route: "/api/jobs", body: [] },
];

for (const { name, read, route, body } of READERS) {
  test(`${name} refuses a well-formed body that carries a refusing status`, async () => {
    const text = JSON.stringify(body);
    const refusing = { get: async () => ({ status: 503, text, json: body }) };
    await assert.rejects(
      () => read(refusing),
      (error) => {
        assert.ok(error.message.includes(route), error.message);
        assert.match(error.message, /503/);
        assert.ok(error.message.includes(text), error.message);
        return true;
      },
    );
  });
}

test("a reader handed a well-formed page answers with its rows", async () => {
  const records = [{ eventType: 1 }, { eventType: 3 }];
  const answering = { get: async () => ({ status: 200, json: { records, totalRecords: 2 } }) };
  assert.deepEqual(await historyRows(answering), records);
});
