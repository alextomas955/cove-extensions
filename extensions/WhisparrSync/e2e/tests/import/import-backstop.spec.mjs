// The backstop reads Whisparr's history for imports no delivery reported. Its first pass records
// where that history ends and imports nothing, because taking the whole past would be a bulk replay.
// Every later pass imports what is at or after that mark.
import { tailContainerLog } from "@cove-extensions/e2e/harness";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { expect, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import {
  armBackstop,
  instanceSettings,
  placeForDelivery,
  readOptions,
  storedConnection,
  storedOptions,
  videoDetail,
  videoPathsIn,
  videosIn,
} from "../../lib/steps.mjs";
import {
  declaredSceneIdentifier,
  historyEventTypeId,
  historyRows,
  instanceState,
} from "../../lib/whisparr-sync-fixtures.mjs";

const SEEDED_ROWS = 3;
const IMPORT_BUDGET_MS = 240_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// The backstop sends Whisparr nothing the setup check gates, and the library has to start empty.
test.use({ setupReady: false });

test("the first pass records where history ends and imports nothing, and a later pass imports both files of a scene as one item", async ({
  isolatedCove,
  connected,
}) => {
  const { api, instance, whisparr } = connected;

  await whisparr.seedHistory({ count: SEEDED_ROWS });
  const importedEventType = historyEventTypeId(whisparr);

  // A file the first pass could import, so that it imports nothing is a claim a defect can break.
  const past = await placeForDelivery(isolatedCove);
  await whisparr.seedHistory({
    count: 1,
    eventTypes: [importedEventType],
    data: [{ importedPath: past.reportedPath }],
    expectedTotal: SEEDED_ROWS + 1,
  });

  const configured = await storedOptions(api);
  expect(
    storedConnection(configured)?.BackstopWatermarkUtc ?? null,
    "a mark was stored before any pass had run",
  ).toBeNull();
  expect(await videosIn(api), "Cove already held a video").toEqual([]);
  const before = await instanceState(instance);

  await armBackstop(api, configured, "the first backstop pass to record where history ends");
  expect(await videosIn(api), "the first pass imported a file from the past").toEqual([]);

  // One row of one kind, because the seeder spaces rows apart and only the newest is sure to be
  // after the mark.
  const later = await placeForDelivery(isolatedCove);
  await whisparr.seedHistory({
    count: 1,
    eventTypes: [importedEventType],
    data: [{ importedPath: later.reportedPath }],
    expectedTotal: SEEDED_ROWS + 2,
  });

  // The record on the mark is read again by design, so the past file arrives on this pass too. Both
  // records name the instance's one scene.
  const expected = [past.covePath, later.covePath].sort();
  await pollUntil(
    () => videoPathsIn(api),
    (paths) => expected.every((path) => paths.includes(path)),
    {
      timeoutMs: IMPORT_BUDGET_MS,
      intervalMs: 2_000,
      label: "Cove to hold the file on the mark and the file after it",
    },
  ).catch(async (cause) => {
    const recorded = await readOptions(api);
    const walked = (await historyRows(instance)).map(({ date, eventType, data }) => ({
      date,
      eventType,
      data,
    }));
    throw new Error(
      `${cause.message}\nExpected ${expected.join(" and ")}.\n` +
        `The extension recorded: mark ${storedConnection(recorded)?.BackstopWatermarkUtc}, ` +
        `health ${JSON.stringify(recorded?.ImportHealth)}, ` +
        `refusals ${JSON.stringify(instanceSettings(recorded)?.ImportRefusals)}.\n` +
        `The page the walk reads holds:\n${JSON.stringify(walked, null, 2)}\n` +
        `The host's log tail:\n${await tailContainerLog(isolatedCove.container, { lines: 40 })}`,
    );
  });

  const videos = await videosIn(api);
  expect(videos, "the backstop did not join both files into one item").toHaveLength(1);
  const held = await videoDetail(api, videos[0].id);
  expect(held.files.map((file) => file.path).sort()).toEqual(expected);
  expect(held.remoteIds).toEqual([
    { endpoint: STASHDB_ENDPOINT, remoteId: await declaredSceneIdentifier(instance) },
  ]);

  expect(await instanceState(instance), "the backstop changed the instance").toEqual({
    notifications: before.notifications,
    historyRecords: SEEDED_ROWS + 2,
  });
});
