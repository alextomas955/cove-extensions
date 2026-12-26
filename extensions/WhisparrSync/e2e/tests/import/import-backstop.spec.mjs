// The backstop reads Whisparr's history for imports no delivery reported. Connecting sets where it
// starts, so history from before the connection is never taken, and every pass imports what is at
// or after its mark.
import { expect } from "@cove-extensions/e2e";
import { tailContainerLog } from "@cove-extensions/e2e/harness";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { videoDetail, videoPathsIn, videosIn } from "../../lib/cove-videos.mjs";
import { placeForDelivery } from "../../lib/delivery-steps.mjs";
import {
  instanceSettings,
  readOptions,
  restartWorker,
  storedConnection,
  storedOptions,
} from "../../lib/extension-state.mjs";
import { STASHDB_STUB_SERVER } from "../../lib/provider-stub.mjs";
import {
  declaredSceneIdentifier,
  historyEventTypeId,
  historyRows,
  instanceState,
} from "../../lib/whisparr-instance.mjs";

const SEEDED_ROWS = 3;
const IMPORT_BUDGET_MS = 240_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// The backstop sends Whisparr nothing the setup check gates, and the library has to start empty.
// Cove imports only once it has a metadata server for the instance's source.
test.use({ setupReady: false, stashdbStub: true });

test("history from before the connection is never imported, and a pass imports both later files of a scene as one item", async ({
  isolatedCove,
  connected,
}) => {
  const { api, instance, whisparr } = connected;

  // Dated an hour back, before the connecting save the fixture made.
  await whisparr.seedHistory({ count: SEEDED_ROWS, minutesAgo: 70 });
  const importedEventType = historyEventTypeId(whisparr);

  // A file a pass could import, so that none does is a claim a defect can break.
  const past = await placeForDelivery(isolatedCove);
  await whisparr.seedHistory({
    count: 1,
    eventTypes: [importedEventType],
    data: [{ importedPath: past.reportedPath }],
    minutesAgo: 60,
    expectedTotal: SEEDED_ROWS + 1,
  });

  const configured = await storedOptions(api);
  expect(
    Date.parse(storedConnection(configured)?.BackstopWatermarkUtc ?? ""),
    "connecting did not set the mark after the history it found",
  ).toBeGreaterThan(Date.now() - 30 * 60_000);
  expect(await videosIn(api), "Cove already held a video").toEqual([]);
  const before = await instanceState(instance);

  // Two files of the instance's one scene, each recorded after the connection.
  const later = [await placeForDelivery(isolatedCove), await placeForDelivery(isolatedCove)];
  for (const [index, file] of later.entries()) {
    await whisparr.seedHistory({
      count: 1,
      eventTypes: [importedEventType],
      data: [{ importedPath: file.reportedPath }],
      expectedTotal: SEEDED_ROWS + 2 + index,
    });
  }

  await restartWorker(api);

  const expected = later.map((file) => file.covePath).sort();
  await pollUntil(
    () => videoPathsIn(api),
    (paths) => expected.every((path) => paths.includes(path)),
    {
      timeoutMs: IMPORT_BUDGET_MS,
      intervalMs: 2_000,
      label: "Cove to hold both files recorded after the connection",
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
  expect(
    held.files.map((file) => file.path).sort(),
    "a pass imported the file recorded before the connection",
  ).toEqual(expected);
  expect(held.remoteIds).toEqual([
    { endpoint: STASHDB_STUB_SERVER.endpoint, remoteId: await declaredSceneIdentifier(instance) },
  ]);

  expect(await instanceState(instance), "the backstop changed the instance").toEqual({
    notifications: before.notifications,
    historyRecords: SEEDED_ROWS + 3,
  });
});
