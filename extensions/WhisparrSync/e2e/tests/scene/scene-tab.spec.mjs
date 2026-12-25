// The scene tab on a video detail page, in a real Cove against a real Whisparr. Each state is
// checked on the instance as well as on the tab, so a tab that only paints what a press asked for
// fails.
import { randomUUID } from "node:crypto";

import {
  expect,
  searching,
  seedCoveVideo,
  SPEC_BUDGET_MS,
  test,
  whisparrActivity,
} from "../../lib/connected-fixture.mjs";
import { STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { fileRowsAfter } from "../../lib/reflect-owned-steps.mjs";
import { hostDetailTabs, visit } from "../../lib/steps.mjs";

// The shipped wording, typed by hand because it is asserted here.
const TAB_LABEL = "Whisparr";
const MONITORED = "Monitored";
const UNMONITORED = "Unmonitored";
const NOT_ADDED = "Not added";
const EXCLUDED = "Excluded";
const ADD = "Add to Whisparr";
const MONITOR = "Monitor";
const UNMONITOR = "Unmonitor";
const SEARCH = "Search";
const EXCLUDE = "Exclude";
const EXCLUDE_CAPTION = /Exclude also unmonitors it\.$/;
const REMOVE_EXCLUSION = "Remove exclusion";
const INSTANCE_REFUSED =
  "Whisparr refused the change. Nothing was changed. The reason is in Whisparr's System → Log Files.";
const SEARCH_IS_WITH_WHISPARR = "Whisparr is searching for this scene.";
const LINK_MY_FILE = "Link my file";
const FILE_NOTICE_TITLE = "Whisparr does not have your file";
// The run's own summary counts the file it linked.
const LINK_RESULT = /\blinked\b/;

const LONG_PROFILE_NAME =
  "A quality profile a reader named at length, far wider than the narrowest page offered";
const LONG_CUTOFF_GROUP_NAME =
  "A quality group a reader named at length, far wider than the narrowest page offered";

const NARROW_VIEWPORT = { width: 360, height: 740 };

const TAB_BUDGET_MS = 30_000;
const REGION_BUDGET_MS = 90_000;
const LINK_RUN_BUDGET_MS = 60_000;
const REREAD_BUDGET_MS = 30_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

const whisparrTab = (page) => page.getByRole("tab", { name: TAB_LABEL, exact: true }).first();

// Exact, because a disabled control carries its reason in its name. Inside the detail sidebar,
// because the host's header has a Search button of its own on every page.
const sceneControl = (page, name) =>
  page.getByTestId("media-detail-layout-sidebar").getByRole("button", { name, exact: true });

async function openSceneTab(page, baseUrl, videoId) {
  await visit(page, baseUrl, `/video/${String(videoId)}`, hostDetailTabs(page), "the video page");
  await expect(whisparrTab(page), `the host drew no ${TAB_LABEL} tab`).toBeVisible({
    timeout: TAB_BUDGET_MS,
  });
  await whisparrTab(page).click();
}

/**
 * Seeds one scene on both sides. The instance's entry is written into its own datastore, because an
 * add through its API resolves the identifier against the vendor's metadata service.
 */
async function seedScene(coveApi, whisparr, { monitored, qualityProfileId }) {
  const remoteId = randomUUID();
  const title = `Held ${remoteId.slice(0, 8)}`;
  await whisparr.seedEntity({
    kind: "scene",
    foreignId: remoteId,
    title,
    monitored,
    ...(qualityProfileId === undefined ? {} : { qualityProfileId }),
  });
  const video = await seedCoveVideo(coveApi, {
    title,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
  });
  return { ...video, remoteId };
}

/** One scene's whole movie resource, or undefined where the instance holds none. */
async function sceneResource(api, remoteId) {
  const held = await api.get(`/api/v5/movie?stashId=${encodeURIComponent(remoteId)}`);
  expect(held.status, `the instance answered: ${held.text}`).toBe(200);
  return held.json[0];
}

/** Asserts that the instance and the tab both put the scene in `state`. */
async function expectState(page, api, remoteId, state) {
  const exclusions = await api.get("/api/v5/exclusions");
  expect(exclusions.status, `the instance answered: ${exclusions.text}`).toBe(200);
  const row = await sceneResource(api, remoteId);
  let onInstance = row?.monitored ? MONITORED : UNMONITORED;
  if (row === undefined) onInstance = NOT_ADDED;
  if (exclusions.json.some((entry) => entry.foreignId === remoteId)) onInstance = EXCLUDED;
  expect(onInstance, "the instance holds the scene in another state").toBe(state);

  await expect(
    page.getByText(state, { exact: true }),
    `the instance answers "${state}" and the tab does not read it`,
  ).toBeVisible({ timeout: REGION_BUDGET_MS });
}

/**
 * Puts a quality profile on the instance under the two long names and answers with its id. Its cutoff
 * is a quality group, because a single quality has a fixed name. It allows upgrades, because the tab
 * names a cutoff only then.
 */
async function seedLongNamedProfile(api) {
  const { id: _, ...template } = (await api.get("/api/v5/qualityprofile")).json[0];
  const group = template.items.find((item) => item.items?.length > 0);
  const made = await api.post("/api/v5/qualityprofile", {
    ...template,
    name: LONG_PROFILE_NAME,
    upgradeAllowed: true,
    cutoff: group.id,
    items: template.items.map((item) =>
      item === group ? { ...item, name: LONG_CUTOFF_GROUP_NAME, allowed: true } : item,
    ),
  });
  expect(made.status, `the instance refused the profile: ${made.text}`).toBe(201);
  return made.json.id;
}

/** The member paths at which two resources differ. */
function differingPaths(before, after, path = "") {
  const shape = (value) =>
    value === null ? "null" : Array.isArray(value) ? "array" : typeof value;
  if (shape(before) !== shape(after)) return [path];
  if (shape(before) === "object" || shape(before) === "array") {
    const members = [...new Set([...Object.keys(before), ...Object.keys(after)])];
    return members.flatMap((member) =>
      differingPaths(before[member], after[member], path === "" ? member : `${path}.${member}`),
    );
  }
  return before === after ? [] : [path];
}

/**
 * Keeps the instance busy with another file until the answered function is called.
 *
 * The instance runs one command that needs the disk at a time, so an import queued behind this scan
 * waits for it. The file scanned is a named pipe, and opening one blocks until something writes to
 * it. The pipe is named for a scene of its own, because the scan opens only a file it can match.
 */
async function occupyDiskQueue(whisparr) {
  const title = "Harbour";
  await whisparr.seedEntity({ kind: "scene", foreignId: randomUUID(), title });

  const pipe = `/tmp/${title}.mp4`;
  const run = async (line) => {
    const ran = await whisparr.container.exec(["sh", "-c", line], { user: "root" });
    expect(ran.exitCode, `\`${line}\` failed in the instance: ${ran.output}`).toBe(0);
  };
  await run(`mkfifo -m 666 '${pipe}'`);
  const scan = await whisparr.api.post("/api/v5/command", {
    name: "DownloadedMoviesScan",
    path: pipe,
  });
  expect(scan.status, `the instance took no scan: ${scan.text}`).toBe(201);

  // Moved before it is opened, so the scan finds no file to go on with and ends.
  return () => run(`mv '${pipe}' '${pipe}.done' && : <> '${pipe}.done'`);
}

test.describe("scene tab", () => {
  test("states what Whisparr holds, and a long name truncates inside its block", async ({
    page,
    baseUrl,
    connected,
  }) => {
    const { api: coveApi, instance, whisparr } = connected;
    const scene = await seedScene(coveApi, whisparr, {
      monitored: true,
      qualityProfileId: await seedLongNamedProfile(instance),
    });

    await page.setViewportSize(NARROW_VIEWPORT);
    await openSceneTab(page, baseUrl, scene.id);
    await expectState(page, instance, scene.remoteId, MONITORED);

    for (const name of [LONG_PROFILE_NAME, LONG_CUTOFF_GROUP_NAME]) {
      const value = page.getByTitle(name, { exact: true });
      await expect(value).toHaveText(name);
      const layout = await value.evaluate((el) => {
        const block = el.closest("dl");
        return {
          truncated: el.scrollWidth > el.clientWidth,
          blockOverflow: block.scrollWidth - block.clientWidth,
          pastColumn:
            block.getBoundingClientRect().right >
            block.closest("section").getBoundingClientRect().right,
        };
      });
      expect(layout, `the layout around "${name}"`).toEqual({
        truncated: true,
        blockOverflow: 0,
        pastColumn: false,
      });
    }
  });

  test("add, monitor, search, unmonitor and exclude act on the instance", async ({
    page,
    baseUrl,
    connected,
  }) => {
    const { api: coveApi, instance, whisparr } = connected;

    await test.step("add", async () => {
      const remoteId = randomUUID();
      const absent = await seedCoveVideo(coveApi, {
        title: "Absent",
        remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
      });
      await openSceneTab(page, baseUrl, absent.id);
      await sceneControl(page, ADD).click();

      // The instance resolves an add against its own metadata service, which the sealed container
      // cannot reach, so its refusal is what shows that the press arrived.
      await expect(page.getByText(INSTANCE_REFUSED)).toBeVisible({ timeout: REGION_BUDGET_MS });
      await expectState(page, instance, remoteId, NOT_ADDED);
    });

    const { id, remoteId } = await seedScene(coveApi, whisparr, {
      monitored: false,
    });
    await openSceneTab(page, baseUrl, id);
    await expectState(page, instance, remoteId, UNMONITORED);

    await test.step("monitor, which leaves every other field alone", async () => {
      const before = await sceneResource(instance, remoteId);
      await sceneControl(page, MONITOR).click();
      await expect(sceneControl(page, UNMONITOR)).toBeVisible({ timeout: REGION_BUDGET_MS });
      await expectState(page, instance, remoteId, MONITORED);
      expect(differingPaths(before, await sceneResource(instance, remoteId))).toEqual([
        "monitored",
      ]);
    });

    await test.step("search", async () => {
      await sceneControl(page, SEARCH).click();
      await expect(page.getByText(SEARCH_IS_WITH_WHISPARR)).toBeVisible({
        timeout: REGION_BUDGET_MS,
      });
      const { commandNames } = await whisparrActivity(instance);
      expect(
        searching(commandNames),
        `the instance ran no search: ${commandNames.join(", ")}`,
      ).not.toEqual([]);
    });

    await test.step("unmonitor", async () => {
      await sceneControl(page, UNMONITOR).click();
      await expect(sceneControl(page, MONITOR)).toBeVisible({ timeout: REGION_BUDGET_MS });
      await expectState(page, instance, remoteId, UNMONITORED);
    });

    await test.step("exclude a monitored scene, then remove the exclusion", async () => {
      await sceneControl(page, MONITOR).click();
      await expect(sceneControl(page, UNMONITOR)).toBeVisible({ timeout: REGION_BUDGET_MS });
      await expect(page.getByText(EXCLUDE_CAPTION)).toBeVisible();

      await sceneControl(page, EXCLUDE).click();
      await expect(sceneControl(page, REMOVE_EXCLUSION)).toBeVisible({
        timeout: REGION_BUDGET_MS,
      });
      await expectState(page, instance, remoteId, EXCLUDED);
      expect(
        (await sceneResource(instance, remoteId)).monitored,
        "the instance still monitors the excluded scene",
      ).toBe(false);

      await sceneControl(page, REMOVE_EXCLUSION).click();
      await expect(sceneControl(page, EXCLUDE)).toBeVisible({ timeout: REGION_BUDGET_MS });
      await expectState(page, instance, remoteId, UNMONITORED);
    });
  });

  test.describe("for a scene whose file only Cove has", () => {
    test.use({ ownedMedia: true });

    test("the missing-file notice clears after Link my file, with no reload", async ({
      page,
      baseUrl,
      connected,
    }) => {
      const { instance, owned, whisparr } = connected;
      const releaseDiskQueue = await occupyDiskQueue(whisparr);

      await openSceneTab(page, baseUrl, owned.video.id);

      const notice = page.getByRole("region", { name: FILE_NOTICE_TITLE, exact: true });
      await expect(
        notice,
        "the tab draws no notice for a scene the instance holds with no file",
      ).toBeVisible({ timeout: REGION_BUDGET_MS });

      const readAfterRun = page.waitForResponse((response) =>
        new URL(response.url()).pathname.endsWith(`/scene/${String(owned.video.id)}`),
      );
      await sceneControl(page, LINK_MY_FILE).click();
      const result = page.getByRole("status").filter({ hasText: LINK_RESULT });
      await expect(result, "the run did not report that it finished").toBeVisible({
        timeout: LINK_RUN_BUDGET_MS,
      });

      // The run queues the import and ends without waiting for it, so only a later read can find the
      // file.
      await readAfterRun;
      await expect(
        notice,
        "the notice cleared while the instance's import was still waiting",
      ).toBeVisible();

      await releaseDiskQueue();
      const imported = await fileRowsAfter(instance, owned.entryId);
      expect(
        imported.settled,
        `the instance never imported the file; its file rows last read ${imported.note}`,
      ).toBe(true);
      await expect(
        notice,
        "the instance holds the file and the tab still says that it has none",
      ).toHaveCount(0, { timeout: REREAD_BUDGET_MS });
      await expect(sceneControl(page, LINK_MY_FILE)).toHaveCount(0);

      // The line belongs to the press, so a page that reloaded would have lost it.
      await expect(result, "the run's result line went away with the notice").toBeVisible();
    });
  });
});
