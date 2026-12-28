import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  SCOPE_FUTURE_SCENES,
  VERB_LABEL,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  ACTION_ADD_MY_SCENES,
  ACTION_SEARCH_ALL_MONITORED,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
  WHISPARR_NO_USABLE_ID,
  WHISPARR_NOT_MONITORED,
} from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { followJob } from "../../lib/job-steps.mjs";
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
  whisparrActivity,
  whisparrEntity,
} from "../../lib/whisparr-instance.mjs";
import {
  seedCovePerformer,
  seedCoveStudio,
  seedCoveVideo,
} from "../../lib/whisparr-sync-fixtures.mjs";

// Typed by hand, because the wording is asserted.
const NO_STASHDB_LINK_FOR_THIS_STUDIO = "This studio has no StashDB ID";
const HOW_TO_LINK_THIS_STUDIO =
  'Whisparr finds studios only by StashDB ID. Add it under "Remote IDs" in the studio\'s Edit dialog.';
const SCENE_ADDED = "1 scene added.";
const MONITORED_FOR_NEW_RELEASES = "Whisparr: Monitored, new releases";
const OLDER_SCENES_ARE_NOT_MONITORED =
  "Whisparr adds older scenes without monitoring them. For this it needs a tag name in its settings. If there is " +
  "none, Cove fills one in.";
const QUALITY_PROFILE = "Quality profile";

const CONTROL_BUDGET_MS = 60_000;
const GESTURE_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });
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
  ).toBeVisible({ timeout: GESTURE_BUDGET_MS });
}

/** The status leads the control's accessible name. */
const controlReading = (page, status) =>
  page.getByRole("button", { name: new RegExp(`^${status}`) });

async function expectControlLeftOfEdit(page, baseUrl, path) {
  await visit(page, `${baseUrl}${path}`, hostEditButton(page), path);
  const control = controlReading(page, WHISPARR_IN_WHISPARR_NOT_MONITORED);
  await expect(control).toBeEnabled({ timeout: CONTROL_BUDGET_MS });

  const controlBox = await control.boundingBox();
  const editBox = await hostEditButton(page).boundingBox();
  expect(controlBox.x, `${path}: the control is not to the left of Edit`).toBeLessThan(editBox.x);
}

test("the control is drawn on both detail pages, and monitors a studio, adds its scenes and unmonitors it, and starts a search only from its search row", async ({
  page,
  baseUrl,
  connected,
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
  const sceneId = `cove-e2e-scene-${run}`;
  await seedCoveVideo(api, {
    title: `Scene ${run}`,
    studioId: studio.id,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: sceneId }],
  });
  const unlinkedStudio = await seedCoveStudio(api, { name: `Unlinked ${run}` });

  await expectControlLeftOfEdit(page, baseUrl, `/performer/${String(performer.id)}`);

  await visit(
    page,
    `${baseUrl}/studio/${String(unlinkedStudio.id)}`,
    hostEditButton(page),
    "the unlinked studio's detail page",
  );
  const refused = controlReading(page, WHISPARR_NO_USABLE_ID);
  await expect(refused).toBeEnabled({ timeout: CONTROL_BUDGET_MS });
  await refused.click();
  await expect(
    page.getByRole("region", { name: NO_STASHDB_LINK_FOR_THIS_STUDIO, exact: true }),
  ).toContainText(HOW_TO_LINK_THIS_STUDIO);

  await expectControlLeftOfEdit(page, baseUrl, `/studio/${String(studio.id)}`);

  const held = controlReading(page, WHISPARR_IN_WHISPARR_NOT_MONITORED);
  const menu = page.getByRole("menu", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED });
  const urlBeforeTheMenu = page.url();
  await held.click();
  await expect(menu).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(menu).toBeHidden();
  expect(page.url(), "the host page reacted to the Escape that closed the menu").toBe(
    urlBeforeTheMenu,
  );

  const before = await whisparrActivity(instance);

  await held.click();
  await menu.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES, exact: true }).click();
  const monitoring = page.waitForResponse((response) =>
    new URL(response.url()).pathname.endsWith("/monitor"),
  );
  await confirmAction(page, SCOPE_FUTURE_SCENES);
  const monitorJob = (await (await monitoring).json()).jobId;

  await expect.poll(studioMonitored, { timeout: GESTURE_BUDGET_MS }).toBe(true);
  await expect
    .poll(
      async () => {
        const { json } = await api.get(
          extensionRoute(`entity/studio/${String(studio.id)}/monitoring`),
        );
        return { monitored: json?.monitored, refusal: json?.refusal?.kind };
      },
      { timeout: GESTURE_BUDGET_MS },
    )
    .toEqual({ monitored: true, refusal: "none" });
  // A confirmed row closes the menu before its dialog opens, so it is opened again.
  const monitored = controlReading(page, WHISPARR_MONITORED);
  await expect(monitored).toBeVisible({ timeout: GESTURE_BUDGET_MS });
  await expect(monitoredMenu(page)).toBeHidden();
  // The page reads the studio again when the job ends, and its rows take no press meanwhile.
  await followJob(api, monitorJob, "the job behind the monitor press");
  await visit(page, `${baseUrl}/studio/${String(studio.id)}`, monitored, "the monitored studio");
  await monitored.click();

  const enqueued = page.waitForResponse((response) =>
    new URL(response.url()).pathname.endsWith("/add-my-scenes"),
  );
  await monitoredMenu(page)
    .getByRole("menuitem", { name: ACTION_ADD_MY_SCENES, exact: true })
    .click();
  const { jobId } = await (await enqueued).json();
  await followJob(api, jobId, "the add-my-scenes run");
  await expect(page.getByRole("status").filter({ hasText: SCENE_ADDED })).toBeVisible({
    timeout: GESTURE_BUDGET_MS,
  });
  expect((await sceneResource(instance, sceneId))?.monitored).toBe(false);

  expect(
    searching(await commandNamesWhenIdle(instance)),
    "a search was started before one was asked for",
  ).toEqual([]);
  expect((await whisparrActivity(instance)).queueTotal).toBe(before.queueTotal);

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
  await expect.poll(studioMonitored, { timeout: GESTURE_BUDGET_MS }).toBe(false);
  await expect(held).toBeVisible({ timeout: GESTURE_BUDGET_MS });
});

test("a studio and a performer monitored for new releases get the scenes that come out later, and have the older ones unmonitored", async ({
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
    ).toBeVisible({ timeout: GESTURE_BUDGET_MS });

    await expect
      .poll(async () => (await scenesOnInstance(foreignId)).map((scene) => scene?.monitored), {
        timeout: GESTURE_BUDGET_MS,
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
  for (const { kind, foreignId } of entities) {
    await expect
      .poll(async () => (await sceneResource(instance, newSceneOf(foreignId)))?.monitored, {
        timeout: GESTURE_BUDGET_MS,
        message: `Whisparr did not add the new scene of the ${kind} as monitored`,
      })
      .toBe(true);
    expect((await scenesOnInstance(foreignId)).map((scene) => scene.monitored)).toEqual([
      false,
      false,
    ]);
  }
  expect((await sceneResource(instance, newSceneOf(performer.foreignId))).qualityProfileId).toBe(
    other.id,
  );

  // Whisparr's refresh of a new scene finds the performer, moves the scene's folder and saves the scene
  // as it was when the refresh began.
  await test.step("an older scene that the user monitors is monitored, also after Whisparr's own refresh of it", async () => {
    await changeNaming(instance, {
      sceneFolderFormat: "{Studio CleanTitle}/{Scene Performers} - {Scene CleanTitle}",
    });
    const older = sceneIdOf(studio.foreignId);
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

  expect(await olderAfter("futureScenes")).toEqual([false, false]);
  expect(await olderAfter("allScenes")).toEqual([true, true]);
  expect(await olderAfter("futureScenes")).toEqual([true, true]);
});
