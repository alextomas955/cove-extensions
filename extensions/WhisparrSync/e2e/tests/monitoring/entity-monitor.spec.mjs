import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  SCOPE_FUTURE_SCENES,
  VERB_LABEL,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  ACTION_SEARCH_ALL_MONITORED,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
  WHISPARR_NOT_MONITORED,
} from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { ownFile, test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, STASHDB_ENDPOINT, WHISPARR_ROOT } from "../../lib/contract.mjs";
import { expectRecorded, followJob } from "../../lib/job-steps.mjs";
import { confirmAction, hostEditButton, monitoredMenu } from "../../lib/page-steps.mjs";
import {
  castPerformerId,
  newSceneIsOut,
  newSceneOf,
  olderScenesOf,
  sceneIdOf,
  studioWithScenesId,
} from "../../lib/provider-stub.mjs";
import {
  changeHostSettings,
  changeNaming,
  commandNamesWhenIdle,
  exclusionsOf,
  hostSettings,
  instanceRead,
  profilesBeside,
  sceneResource,
  searching,
  whisparrAcquisitionSurface,
  whisparrEntity,
} from "../../lib/whisparr-instance.mjs";
import { seedCovePerformer, seedCoveStudio } from "../../lib/whisparr-sync-fixtures.mjs";

// Typed by hand, because the wording is asserted.
const SCENE_SYNCED = "1 scene added, 1 file linked.";
const MONITORED_FOR_NEW_RELEASES = "Whisparr: Monitored, new releases";
const OLDER_SCENES_ARE_NOT_MONITORED =
  "Older scenes are added unmonitored, but those Whisparr already monitors can still download.\n\nIf Whisparr has " +
  "no tag names for older scenes, Cove enters them.";
const QUALITY_PROFILE = "Quality profile";

test.use({ stashdbStub: true });

/** Chooses the profile in the open menu of a studio or performer, and waits until the page says so. */
async function changeQualityProfile(page, name) {
  await monitoredMenu(page).getByRole("menuitem", { name: QUALITY_PROFILE, exact: true }).click();
  await page
    .getByRole("menu", { name: QUALITY_PROFILE, exact: true })
    .getByRole("menuitemradio", { name, exact: true })
    .click();
  await expect(
    page.getByRole("status").filter({ hasText: `${QUALITY_PROFILE}: ${name}.` }),
  ).toBeVisible();
}

/** The status leads the control's accessible name. */
const controlReading = (page, status) =>
  page.getByRole("button", { name: new RegExp(`^${status}`) });

async function expectControlDrawn(page, baseUrl, path) {
  await visit(page, `${baseUrl}${path}`, hostEditButton(page), path);
  await expect(controlReading(page, WHISPARR_IN_WHISPARR_NOT_MONITORED)).toBeEnabled();
}

test("the control is drawn on both detail pages, and monitors a studio, syncs its scenes, changes its quality profile and unmonitors it, and starts a search only from its search row", async ({
  page,
  baseUrl,
  connected,
  isolatedCove,
}) => {
  const { api, instance, studio, studioMonitored, whisparr } = connected;

  expect(await whisparrAcquisitionSurface(instance)).toEqual({ indexers: 0, downloadClients: 0 });
  expect(await studioMonitored()).toBe(false);

  const run = randomUUID().slice(0, 8);
  const performerForeignId = `cove-e2e-performer-${run}`;
  await whisparr.seedEntity({
    kind: "performer",
    foreignId: performerForeignId,
    title: `Cove E2E Performer ${run}`,
  });
  const performer = await seedCovePerformer(api, {
    name: `Held Performer ${run}`,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: performerForeignId }],
  });
  await expectControlDrawn(page, baseUrl, `/performer/${String(performer.id)}`);

  await expectControlDrawn(page, baseUrl, `/studio/${String(studio.id)}`);

  const held = controlReading(page, WHISPARR_IN_WHISPARR_NOT_MONITORED);
  const menu = page.getByRole("menu", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED });
  await held.click();
  await menu.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES, exact: true }).click();
  const monitoring = page.waitForResponse((response) =>
    new URL(response.url()).pathname.endsWith("/monitor"),
  );
  await confirmAction(page, SCOPE_FUTURE_SCENES);
  const monitorJob = (await (await monitoring).json()).jobId;

  await expect.poll(studioMonitored).toBe(true);
  await expect
    .poll(async () => {
      const { json } = await api.get(
        extensionRoute(`entity/studio/${String(studio.id)}/monitoring`),
      );
      return { monitored: json?.monitored, refusal: json?.refusal?.kind };
    })
    .toEqual({ monitored: true, refusal: "none" });
  // A confirmed row closes the menu before its dialog opens, so it is opened again.
  const monitored = controlReading(page, WHISPARR_MONITORED);
  await expect(monitored).toBeVisible();
  await expect(monitoredMenu(page)).toBeHidden();
  // The page reads the studio again when the job ends, and its rows take no press meanwhile.
  await followJob(api, monitorJob, "the job behind the monitor press");

  const sceneId = `cove-e2e-scene-${run}`;
  const sceneFile = { destDir: `${WHISPARR_ROOT}/mine`, destName: "a name I chose 480p.mp4" };
  await ownFile({
    api,
    isolatedCove,
    instanceContainer: whisparr.container,
    instanceMount: WHISPARR_ROOT,
    studio,
    ...sceneFile,
    identity: { endpoint: STASHDB_ENDPOINT, remoteId: sceneId },
  });
  await visit(page, `${baseUrl}/studio/${String(studio.id)}`, monitored, "the monitored studio");
  await monitored.click();

  const enqueued = page.waitForResponse((response) =>
    new URL(response.url()).pathname.endsWith("/sync-scenes"),
  );
  await monitoredMenu(page).getByRole("menuitem", { name: VERB_LABEL.sync, exact: true }).click();
  const { jobId } = await (await enqueued).json();
  await followJob(api, jobId, "the sync");
  await expect(page.getByRole("status").filter({ hasText: SCENE_SYNCED })).toBeVisible();

  expect(
    searching(await commandNamesWhenIdle(instance)),
    "a search was started before one was asked for",
  ).toEqual([]);
  const synced = await sceneResource(instance, sceneId);
  expect(synced?.monitored).toBe(false);
  await expectRecorded(instance, synced.id, [`${sceneFile.destDir}/${sceneFile.destName}`]);

  // The menu closes over an action that starts a job, whose result stands under the control.
  await expect(monitoredMenu(page)).toBeHidden();
  await monitored.click();
  await monitoredMenu(page)
    .getByRole("menuitem", { name: ACTION_SEARCH_ALL_MONITORED, exact: true })
    .click();
  const searched = page.waitForResponse((response) =>
    new URL(response.url()).pathname.endsWith("/search-all-monitored"),
  );
  await confirmAction(page, ACTION_SEARCH_ALL_MONITORED);
  await searched;
  // Read from Whisparr, because the route answers whether or not a command was started.
  expect(
    searching(await commandNamesWhenIdle(instance)),
    "one press did not start exactly one search",
  ).toHaveLength(1);

  const studioForeignId = connected.remoteId;
  const { qualityProfileId } = await whisparrEntity(instance, "studio", studioForeignId);
  const { other } = await profilesBeside(instance, qualityProfileId);
  await expect(monitoredMenu(page)).toBeHidden();
  await monitored.click();
  await changeQualityProfile(page, other.name);
  expect(await whisparrEntity(instance, "studio", studioForeignId)).toMatchObject({
    monitored: true,
    qualityProfileId: other.id,
  });

  await expect(monitoredMenu(page)).toBeHidden();
  await monitored.click();
  await monitoredMenu(page)
    .getByRole("menuitem", { name: VERB_LABEL.unmonitor, exact: true })
    .click();
  await expect.poll(studioMonitored).toBe(false);
  await expect(held).toBeVisible();
});

test("a studio and a performer monitored for new releases get the scenes that come out later, with the quality profile chosen on the page, and have the older ones unmonitored", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance, run, whisparr } = connected;
  await changeHostSettings(instance, { whisparrAlwaysExcludeStudiosAfterTag: "my-own-tag" });
  const scenesOnInstance = async (foreignId) =>
    await Promise.all(olderScenesOf(foreignId).map((sceneId) => sceneResource(instance, sceneId)));
  const tagNames = async (scene) => {
    const tags = await instanceRead(instance, "/api/v5/tag", "list", Array.isArray);
    return scene.tags.map((id) => tags.find((tag) => tag.id === id)?.label);
  };
  const entities = [
    { kind: "studio", foreignId: studioWithScenesId(run), tag: "my-own-tag" },
    { kind: "performer", foreignId: castPerformerId(run), tag: "start-date" },
  ];

  for (const entity of entities) {
    const { kind, foreignId, tag } = entity;
    const seed = kind === "studio" ? seedCoveStudio : seedCovePerformer;
    const { id } = await seed(api, {
      name: `With Scenes ${kind} ${run}`,
      remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: foreignId }],
    });
    entity.id = id;
    const notAdded = controlReading(page, WHISPARR_NOT_MONITORED);
    await visit(page, `${baseUrl}/${kind}/${String(id)}`, notAdded, `the ${kind} page`);
    await notAdded.click();
    await page.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES, exact: true }).click();
    await expect(page.getByRole("dialog")).toContainText(OLDER_SCENES_ARE_NOT_MONITORED);
    const monitoring = page.waitForResponse((response) =>
      new URL(response.url()).pathname.endsWith("/monitor"),
    );
    await confirmAction(page, SCOPE_FUTURE_SCENES);
    const { jobId } = await (await monitoring).json();
    await followJob(api, jobId, `the job behind the monitor press on the ${kind}`);
    await expect(
      page.getByRole("button", { name: MONITORED_FOR_NEW_RELEASES, exact: true }),
    ).toBeVisible();

    await expect
      .poll(async () => (await scenesOnInstance(foreignId)).map((scene) => scene?.monitored), {
        message: `the older scenes of the ${kind} are not all listed unmonitored`,
      })
      .toEqual([false, false]);
    for (const scene of await scenesOnInstance(foreignId)) {
      expect(await tagNames(scene)).toEqual([tag]);
    }
  }
  expect(await exclusionsOf(instance)).toEqual([]);
  expect(await hostSettings(instance)).toMatchObject({
    whisparrAlwaysExcludeStudiosAfterTag: "my-own-tag",
    whisparrAlwaysExcludePerformersAfterTag: "start-date",
  });

  const [studio, performer] = entities;
  const { qualityProfileId } = await whisparrEntity(instance, "performer", performer.foreignId);
  const { other } = await profilesBeside(instance, qualityProfileId);
  await page.getByRole("button", { name: MONITORED_FOR_NEW_RELEASES, exact: true }).click();
  await changeQualityProfile(page, other.name);

  for (const { foreignId } of entities) await newSceneIsOut(whisparr, foreignId);
  await instance.post("/api/v5/command", {
    name: "RefreshStudios",
    studioIds: [(await whisparrEntity(instance, "studio", studio.foreignId)).id],
  });
  await instance.post("/api/v5/command", {
    name: "RefreshPerformers",
    performerIds: [(await whisparrEntity(instance, "performer", performer.foreignId)).id],
  });
  await commandNamesWhenIdle(instance);
  for (const { kind, foreignId } of entities) {
    await expect
      .poll(async () => (await sceneResource(instance, newSceneOf(foreignId)))?.monitored, {
        message: `Whisparr did not add the new scene of the ${kind} as monitored`,
      })
      .toBe(true);
  }
  for (const { foreignId } of entities) {
    expect((await scenesOnInstance(foreignId)).map((scene) => scene.monitored)).toEqual([
      false,
      false,
    ]);
  }
  expect((await sceneResource(instance, newSceneOf(performer.foreignId))).qualityProfileId).toBe(
    other.id,
  );
});

// Whisparr's refresh of a new scene finds the performer, moves the scene's folder and saves the scene
// as it was when the refresh began.
test("an older scene that the user monitors is monitored, also after Whisparr's own refresh of it", async ({
  connected,
}) => {
  const { api, instance, run } = connected;
  const foreignId = studioWithScenesId(run);
  const studio = await seedCoveStudio(api, {
    name: `With Scenes studio ${run}`,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: foreignId }],
  });
  const { json } = await api.post(extensionRoute(`entity/studio/${String(studio.id)}/monitor`), {
    scope: "futureScenes",
  });
  await followJob(api, json?.jobId, "the job behind the monitor press");
  // The refresh of the scene has to run while the press is handled, and not wait behind the studio's.
  await commandNamesWhenIdle(instance);
  await changeNaming(instance, {
    sceneFolderFormat: "{Studio CleanTitle}/{Scene Performers} - {Scene CleanTitle}",
  });
  const older = sceneIdOf(foreignId);
  const pressed = await api.post(
    extensionRoute(`entity/studio/${String(studio.id)}/missing/${older}/monitor`),
    {},
  );
  expect(pressed.json?.refusal?.kind, pressed.text).toBe("none");
  await commandNamesWhenIdle(instance);
  const scene = await sceneResource(instance, older);
  expect(scene.path).toContain("cove-e2e-cast-in-");
  expect(scene.monitored).toBe(true);
});

test("Monitor all scenes gets the older scenes of a performer, and Monitor new releases then leaves them monitored", async ({
  connected,
}) => {
  const { api, instance, run } = connected;
  const foreignId = castPerformerId(run);
  const performer = await seedCovePerformer(api, {
    name: `Cast Performer ${run}`,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: foreignId }],
  });
  const olderAfter = async (scope) => {
    const { json } = await api.post(
      extensionRoute(`entity/performer/${String(performer.id)}/monitor`),
      { scope },
    );
    await followJob(api, json?.jobId, `the job behind ${scope}`);
    return await Promise.all(
      olderScenesOf(foreignId).map(
        async (sceneId) => (await sceneResource(instance, sceneId))?.monitored,
      ),
    );
  };

  // Whisparr does not have the performer yet, so only the metadata source can give the number.
  const withoutId = await seedCovePerformer(api, { name: `Performer Without Id ${run}` });
  const counted = await api.post(extensionRoute("entity/performer/scene-count"), {
    entityIds: [performer.id, withoutId.id],
  });
  expect(counted.json, counted.text).toEqual({
    scenes: olderScenesOf(foreignId).length,
    notCounted: 1,
    source: "stashDb",
  });

  expect(await olderAfter("futureScenes")).toEqual([false, false]);
  expect(await olderAfter("allScenes")).toEqual([true, true]);
  expect(await olderAfter("futureScenes")).toEqual([true, true]);
});

// Whisparr replaces the whole studio, so all that it holds is compared.
test("a studio gets a search name and loses it again, and the rest of the studio stays as it was", async ({
  connected,
}) => {
  const { api, instance, remoteId, studio } = connected;
  const route = (action) => extensionRoute(`entity/studio/${String(studio.id)}/${action}`);
  const asItWas = await whisparrEntity(instance, "studio", remoteId);
  const nameOnThePage = async () => (await api.get(route("monitoring"))).json?.searchName;
  expect(await nameOnThePage()).toBe("");

  const named = await api.post(route("search-name"), { searchName: "  Northern & Films  " });
  expect(named.json, named.text).toMatchObject({ refusal: { kind: "none" } });
  expect(await whisparrEntity(instance, "studio", remoteId)).toEqual({
    ...asItWas,
    searchTitle: "Northern & Films",
  });
  expect(await nameOnThePage()).toBe("Northern & Films");

  const cleared = await api.post(route("search-name"), { searchName: null });
  expect(cleared.json, cleared.text).toMatchObject({ refusal: { kind: "none" } });
  expect(await whisparrEntity(instance, "studio", remoteId)).toEqual(asItWas);
  expect(await nameOnThePage()).toBe("");
  expect(searching(await commandNamesWhenIdle(instance))).toEqual([]);
});
