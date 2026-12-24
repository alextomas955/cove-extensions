// The performers credited on a studio's scenes, which Whisparr keeps hidden until something lists
// them. The backend suite answers for the instance itself. This establishes that a real instance
// takes the editor write the run sends, lists the performers it names, and leaves them unmonitored.
import { randomUUID } from "node:crypto";

import { expect, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, SETTINGS_ROUTE, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { followJob } from "../../lib/steps.mjs";
import { seedCoveVideo, whisparrEntity } from "../../lib/whisparr-sync-fixtures.mjs";

test.describe.configure({ timeout: SPEC_BUDGET_MS });

async function linkMyFiles(api, studio, label) {
  const started = await api.post(
    extensionRoute(`entity/studio/${String(studio.id)}/reflect-owned`),
  );
  expect(
    started.json?.refusal ?? "absent",
    `${label} refused before it started: ${String(started.text).slice(0, 300)}`,
  ).toBe("none");
  return await followJob(api, started.json.jobId, label);
}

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

  const owned = await linkMyFiles(api, studio, "the run under the default choice");

  expect(owned.summary).toContain("2 performers listed in Whisparr");
  expect(await listing(instance, credited)).toEqual([
    { visibility: "visible", monitored: false },
    { visibility: "visible", monitored: false },
    { visibility: "hidden", monitored: false },
  ]);

  await choosePerformers(api, "inEveryScene");
  const every = await linkMyFiles(api, studio, "the run listing every performer");

  expect(every.summary).toContain("1 performer listed in Whisparr");
  expect(await listing(instance, credited)).toEqual([
    { visibility: "visible", monitored: false },
    { visibility: "visible", monitored: false },
    { visibility: "visible", monitored: false },
  ]);

  // The write Whisparr's own bulk edit sends when a person hides a performer.
  const hidden = await whisparrEntity(instance, "performer", ownedOne.foreignId);
  const hiding = await instance.put("/api/v5/performer/editor", {
    performerIds: [hidden.id],
    visibility: "hidden",
  });
  expect(
    hiding.status,
    `hiding a performer failed: ${String(hiding.text).slice(0, 300)}`,
  ).toBeLessThan(300);
  await linkMyFiles(api, studio, "the run after a person hid a performer");

  expect(await listing(instance, credited)).toEqual([
    { visibility: "hidden", monitored: false },
    { visibility: "visible", monitored: false },
    { visibility: "visible", monitored: false },
  ]);
});
