// Whisparr keeps the performers credited on a studio's scenes hidden until something lists them.
// The backend suite answers for Whisparr itself. This shows that a real Whisparr takes the editor
// write the run sends.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";

import { test } from "../../lib/connected-fixture.mjs";
import { SETTINGS_ROUTE, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { syncMyScenes } from "../../lib/job-steps.mjs";
import { whisparrEntity } from "../../lib/whisparr-instance.mjs";
import { seedCoveVideo } from "../../lib/whisparr-sync-fixtures.mjs";

async function choosePerformers(api, choice) {
  const saved = await api.put(SETTINGS_ROUTE, { connection: null, performersInWhisparr: choice });
  expect(saved.status, `saving the performer choice failed: ${saved.text.slice(0, 300)}`).toBe(200);
}

async function listing(instance, performers) {
  return Promise.all(
    performers.map(async ({ foreignId }) => {
      const performer = await whisparrEntity(instance, "performer", foreignId);
      return { visibility: performer?.visibility, monitored: performer?.monitored };
    }),
  );
}

test("a run lists the performers of the scenes you own, then every performer once that is the choice, and monitors none of them", async ({
  connected,
}) => {
  const { api, instance, remoteId, studio, studioName, whisparr } = connected;
  const run = randomUUID().slice(0, 8);
  const [ownedOne, ownedTwo, unowned] = ["a", "b", "c"].map((letter) => ({
    foreignId: `cove-e2e-performer-${letter}-${run}`,
    name: `Credited ${letter.toUpperCase()} ${run}`,
  }));
  const credited = [ownedOne, ownedTwo, unowned];
  for (const { foreignId, name } of credited) {
    await whisparr.seedEntity({ kind: "performer", foreignId, title: name, visibility: "hidden" });
  }
  const ownedScene = `cove-e2e-scene-owned-${run}`;
  await whisparr.seedScenes({
    studioForeignId: remoteId,
    studioTitle: studioName,
    scenes: [
      { foreignId: ownedScene, title: `Owned ${run}`, performers: [ownedOne, ownedTwo] },
      {
        foreignId: `cove-e2e-scene-unowned-${run}`,
        title: `Unowned ${run}`,
        performers: [unowned],
      },
    ],
  });
  await seedCoveVideo(api, {
    title: `Owned ${run}`,
    studioId: studio.id,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: ownedScene }],
  });
  expect(await listing(instance, credited)).toEqual([
    { visibility: "hidden", monitored: false },
    { visibility: "hidden", monitored: false },
    { visibility: "hidden", monitored: false },
  ]);

  const first = await syncMyScenes(api, studio, "the sync under the default choice");
  expect(first.summary).toBe(
    "Whisparr already has all your scenes and files. 2 performers now shown in Whisparr.",
  );

  expect(await listing(instance, credited)).toEqual([
    { visibility: "visible", monitored: false },
    { visibility: "visible", monitored: false },
    { visibility: "hidden", monitored: false },
  ]);

  await choosePerformers(api, "inEveryScene");
  const second = await syncMyScenes(api, studio, "the sync listing every performer");
  expect(second.summary).toBe(
    "Whisparr already has all your scenes and files. 1 performer now shown in Whisparr.",
  );

  expect(await listing(instance, credited)).toEqual([
    { visibility: "visible", monitored: false },
    { visibility: "visible", monitored: false },
    { visibility: "visible", monitored: false },
  ]);

  // The write Whisparr's own bulk edit sends when a user hides a performer.
  const hidden = await whisparrEntity(instance, "performer", ownedOne.foreignId);
  const hiding = await instance.put("/api/v5/performer/editor", {
    performerIds: [hidden.id],
    visibility: "hidden",
  });
  expect(
    hiding.status,
    `hiding a performer failed: ${String(hiding.text).slice(0, 300)}`,
  ).toBeLessThan(300);
  await syncMyScenes(api, studio, "the sync after a person hid a performer");

  expect(await listing(instance, credited)).toEqual([
    { visibility: "hidden", monitored: false },
    { visibility: "visible", monitored: false },
    { visibility: "visible", monitored: false },
  ]);
});
