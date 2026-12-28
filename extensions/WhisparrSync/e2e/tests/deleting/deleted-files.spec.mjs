// The backend suite hands the extension the delete event itself, and deletes the rows and the file
// before it. This shows what Cove raises for each way to delete, when the file goes, and what
// Whisparr then holds.
import { expect } from "@cove-extensions/e2e";
import { fileOf, hostJobEnd, videoDetail } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { visit } from "@cove-extensions/e2e/visit";

import {
  DELETED_EXCLUDE,
  DELETED_KEEP_MONITORED,
  DELETED_TITLE,
  DELETED_UNMONITOR,
} from "../../../src/WhisparrSync.Ui/src/settings/settingsCopy.ts";
import {
  SYNC_COUNT,
  SYNC_LIBRARY,
  SYNC_ONLY_CHECKS_DELETED_FILES,
} from "../../../src/WhisparrSync.Ui/src/settings/syncing/syncCopy.ts";
import { ownFile, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import {
  COVE_SHARED,
  SETTINGS_PAGE_PATH,
  SETTINGS_ROUTE,
  SETUP_CHECK_ROUTE,
  STASHDB_ENDPOINT,
} from "../../lib/contract.mjs";
import { cleanUpAfter, runLibrary } from "../../lib/job-steps.mjs";
import { changedLongAgo, namesIn, removeOnDisk, TREE_FOLDER } from "../../lib/tree-steps.mjs";
import { exclusionsOf, sceneResource } from "../../lib/whisparr-instance.mjs";

// What Whisparr holds after the delete, for each choice of the setting. The default comes last, so
// that choosing it is a change too.
const BEHAVIORS = [
  {
    behavior: "exclude",
    label: DELETED_EXCLUDE,
    monitored: false,
    excluded: true,
    summary: "1 link removed. 1 scene excluded because you deleted its file.",
  },
  {
    behavior: "keepMonitored",
    label: DELETED_KEEP_MONITORED,
    monitored: true,
    excluded: false,
    summary: "1 link removed.",
  },
  {
    behavior: "unmonitor",
    label: DELETED_UNMONITOR,
    monitored: false,
    excluded: false,
    summary: "1 link removed. 1 scene unmonitored because you deleted its file.",
  },
];

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({ ownedMedia: true });

const linkFolder = (remoteId) => `${COVE_SHARED}/${TREE_FOLDER}/${remoteId}`;

async function choose(api, deletedFileBehavior) {
  const saved = await api.put(SETTINGS_ROUTE, { connection: null, deletedFileBehavior });
  expect(
    saved.json?.settings.deletedFileBehavior,
    `the setting was not saved: ${String(saved.text).slice(0, 300)}`,
  ).toBe(deletedFileBehavior);
}

/** Chooses and saves on the settings page, then opens the page again to read what was kept. */
async function chooseOnThePage(page, baseUrl, label) {
  const choice = page
    .getByRole("radiogroup", { name: DELETED_TITLE, exact: true })
    .getByRole("radio", { name: label, exact: true });
  const open = () => visit(page, `${baseUrl}${SETTINGS_PAGE_PATH}`, choice, "the settings page");
  await open();
  await expect(choice, `"${label}" is chosen before it is pressed`).not.toBeChecked();
  await choice.check();
  await page.getByRole("button", { name: "Save changes", exact: true }).click();
  await expect(page.getByText("Settings saved.", { exact: true })).toBeVisible();
  await open();
  await expect(choice, `"${label}" was not kept`).toBeChecked();
}

/** Seeds a monitored scene, and `files` videos of it in Cove, each with a file of its own. */
async function ownScene({ api, connected, isolatedCove }, name, files = 1) {
  const { run, studio, whisparr } = connected;
  const remoteId = `cove-e2e-${name}-${run}`;
  const title = `Cove E2E ${name} ${run}`;
  const scene = await whisparr.seedEntity({
    kind: "scene",
    foreignId: remoteId,
    title,
    monitored: true,
  });
  const videos = [];
  for (let copy = 1; copy <= files; copy += 1) {
    const video = await ownFile({
      api,
      isolatedCove,
      instanceContainer: whisparr.container,
      studio,
      destDir: scene.path,
      destName: `${title} copy ${String(copy)} 1080p WEBDL.mp4`,
      identity: { endpoint: STASHDB_ENDPOINT, remoteId },
    });
    const { path } = await fileOf(api, video.id);
    // A link is kept for an hour after its file changed.
    await changedLongAgo(isolatedCove.container, path);
    videos.push({ id: video.id, path });
  }
  return { remoteId, title, videos };
}

async function deleteWithFile(api, video) {
  const deleted = await api.delete(
    `/api/videos/${String(video.id)}?deleteFile=true&deleteGenerated=true`,
  );
  expect(
    deleted.status,
    `Cove would not delete the video: ${String(deleted.text).slice(0, 300)}`,
  ).toBeLessThan(300);
}

async function runHostJob(api, route) {
  const started = await api.post(route);
  expect(started.status, `POST ${route}: ${String(started.text).slice(0, 300)}`).toBeLessThan(300);
  return await hostJobEnd(api, started.json.jobId);
}

async function stateOf(instance, remoteId) {
  const held = await sceneResource(instance, remoteId);
  const excluded = (await exclusionsOf(instance)).filter((row) => row.foreignId === remoteId);
  return { monitored: held?.monitored, excluded: excluded.map((row) => row.movieTitle) };
}

test("deleting a video with its file does what the setting says in Whisparr, and frees the space", async ({
  page,
  baseUrl,
  api,
  connected,
  isolatedCove,
}) => {
  const { instance } = connected;
  const cove = isolatedCove.container;
  const settings = await api.get(SETTINGS_ROUTE);
  expect(settings.json?.deletedFileBehavior, "the default is not to unmonitor").toBe("unmonitor");

  const scenes = [];
  for (const { behavior } of BEHAVIORS) {
    scenes.push(await ownScene({ api, connected, isolatedCove }, behavior));
  }
  await runLibrary(api, "the pass that links the files");

  for (const [index, { behavior, label, monitored, excluded, summary }] of BEHAVIORS.entries()) {
    const { remoteId, title, videos } = scenes[index];
    expect(await namesIn(cove, linkFolder(remoteId))).toHaveLength(1);
    expect(await stateOf(instance, remoteId)).toEqual({ monitored: true, excluded: [] });
    await chooseOnThePage(page, baseUrl, label);

    const said = await cleanUpAfter(api, behavior, () => deleteWithFile(api, videos[0]));

    expect(said).toEqual([summary]);
    expect(await stateOf(instance, remoteId), behavior).toEqual({
      monitored,
      excluded: excluded ? [title] : [],
    });
    expect(await namesIn(cove, linkFolder(remoteId)), `${behavior} left the link`).toEqual([]);
  }
  expect(
    await stateOf(instance, connected.owned.registeredAs),
    "a scene whose file is still in the library was changed",
  ).toEqual({ monitored: true, excluded: [] });
});

test("a video deleted while Whisparr is stopped is handled after the first scan once it runs", async ({
  api,
  connected,
  isolatedCove,
}) => {
  const { instance, whisparr } = connected;
  const cove = isolatedCove.container;
  const scenes = [];
  for (const { behavior } of BEHAVIORS) {
    scenes.push(await ownScene({ api, connected, isolatedCove }, behavior));
  }
  await runLibrary(api, "the pass that links the files");

  for (const [index, { behavior, monitored, excluded, summary }] of BEHAVIORS.entries()) {
    const { remoteId, title, videos } = scenes[index];
    await choose(api, behavior);
    await whisparr.stopApp();

    const stopped = await cleanUpAfter(api, `${behavior} with Whisparr stopped`, () =>
      deleteWithFile(api, videos[0]),
    );

    expect(stopped).toEqual([expect.stringMatching(/^Nothing was changed\./)]);
    expect(await namesIn(cove, linkFolder(remoteId)), "the link went too early").toHaveLength(1);

    await whisparr.startApp();
    // The reading that found Whisparr stopped is held for a few seconds, and a scan that ends in them
    // starts no job.
    const checked = await api.post(SETUP_CHECK_ROUTE, {});
    expect(checked.json?.ready, `the setup is not ready: ${checked.text.slice(0, 300)}`).toBe(true);
    expect(await stateOf(instance, remoteId)).toEqual({ monitored: true, excluded: [] });
    const said = await cleanUpAfter(api, `${behavior} with Whisparr back`, () =>
      runHostJob(api, "/api/jobs/scan"),
    );

    expect(said).toEqual([summary]);
    expect(await stateOf(instance, remoteId), behavior).toEqual({
      monitored,
      excluded: excluded ? [title] : [],
    });
    expect(await namesIn(cove, linkFolder(remoteId)), `${behavior} left the link`).toEqual([]);
  }
});

test("a library sync with nothing left to add can be started, and handles a delete that Whisparr missed", async ({
  page,
  baseUrl,
  api,
  connected,
  isolatedCove,
}) => {
  const { instance, whisparr } = connected;
  const { remoteId, videos } = await ownScene({ api, connected, isolatedCove }, "missed");
  await runLibrary(api, "the pass that links the files");
  await whisparr.stopApp();
  await cleanUpAfter(api, "a delete with Whisparr stopped", () => deleteWithFile(api, videos[0]));
  await whisparr.startApp();
  const checked = await api.post(SETUP_CHECK_ROUTE, {});
  expect(checked.json?.ready, `the setup is not ready: ${checked.text.slice(0, 300)}`).toBe(true);

  const card = page.getByRole("region", { name: "Library sync" });
  const count = card.getByRole("button", { name: new RegExp(`^(${SYNC_COUNT}|Count again)$`) });
  await visit(page, `${baseUrl}${SETTINGS_PAGE_PATH}`, count, "the sync card");
  await count.click();
  await expect(card.getByText(SYNC_ONLY_CHECKS_DELETED_FILES, { exact: true })).toBeVisible();

  await card.getByRole("button", { name: SYNC_LIBRARY, exact: true }).click();
  const confirm = page.getByRole("dialog", { name: SYNC_LIBRARY });
  await expect(confirm).toContainText("Whisparr stops monitoring their scenes.");
  await confirm.getByRole("button", { name: SYNC_LIBRARY, exact: true }).click();

  await expect(
    card.getByText(/ 1 link removed\. 1 scene unmonitored because you deleted its file\.$/),
  ).toBeVisible({ timeout: 120_000 });
  expect(await stateOf(instance, remoteId)).toEqual({ monitored: false, excluded: [] });
  expect(await namesIn(isolatedCove.container, linkFolder(remoteId))).toEqual([]);
});

test("a bulk delete and a clean unmonitor their scenes, and a merge and a deleted copy do not", async ({
  api,
  connected,
  isolatedCove,
}) => {
  const { instance } = connected;
  const cove = isolatedCove.container;
  const stack = { api, connected, isolatedCove };
  const bulk = [await ownScene(stack, "bulk-one"), await ownScene(stack, "bulk-two")];
  const cleaned = await ownScene(stack, "cleaned");
  const merged = await ownScene(stack, "merged", 2);
  const attached = await ownScene(stack, "attached", 2);
  await runLibrary(api, "the pass that links the files");
  for (const { remoteId } of [merged, attached]) {
    expect(await namesIn(cove, linkFolder(remoteId))).toHaveLength(2);
  }

  await cleanUpAfter(api, "the bulk delete", async () => {
    const destroyed = await api.post("/api/videos/destroy", {
      ids: bulk.map(({ videos }) => videos[0].id),
      deleteFiles: true,
      deleteGenerated: true,
    });
    expect(destroyed.status, `the bulk delete was refused: ${destroyed.text}`).toBe(202);
  });
  for (const { remoteId } of bulk) {
    expect(await stateOf(instance, remoteId), "bulk delete").toEqual({
      monitored: false,
      excluded: [],
    });
    expect(await namesIn(cove, linkFolder(remoteId))).toEqual([]);
  }

  await removeOnDisk(cove, cleaned.videos[0].path);
  await cleanUpAfter(api, "Cove's Clean", () => runHostJob(api, "/api/jobs/clean"));
  expect(await stateOf(instance, cleaned.remoteId), "clean").toEqual({
    monitored: false,
    excluded: [],
  });
  expect(await namesIn(cove, linkFolder(cleaned.remoteId))).toEqual([]);

  const merge = async ({ videos: [kept, source] }, fileHandling) => {
    const answered = await api.post("/api/videos/merge", {
      targetId: kept.id,
      sourceIds: [source.id],
      fileHandling,
    });
    expect(answered.status, `the merge was refused: ${answered.text.slice(0, 300)}`).toBe(200);
  };

  const removed = await cleanUpAfter(api, "a merge that deletes the copy", () =>
    merge(merged, { mode: "remove", deleteFiles: true }),
  );
  expect(removed).toEqual(["1 link removed."]);
  expect(await namesIn(cove, linkFolder(merged.remoteId))).toHaveLength(1);

  const joined = await cleanUpAfter(api, "a merge that keeps both files", () =>
    merge(attached, { mode: "attach" }),
  );
  expect(joined).toEqual(["No link to a deleted file was found."]);
  expect(await namesIn(cove, linkFolder(attached.remoteId))).toHaveLength(2);

  // Cove reports no delete for a file whose video stays, so the library sync takes its link.
  const [kept, source] = attached.videos;
  const file = (await videoDetail(api, kept.id)).files.find((one) => one.path === source.path);
  const dropped = await api.post("/api/files/delete", {
    fileIds: [file.id],
    deleteFromDisk: true,
  });
  expect(dropped.status, `Cove would not delete the file: ${dropped.text}`).toBeLessThan(300);
  await pollUntil(
    async () => {
      await runLibrary(api, "the pass after a file of a video was deleted");
      return await namesIn(cove, linkFolder(attached.remoteId));
    },
    (names) => names.length === 1,
    { timeoutMs: 60_000, intervalMs: 2_000, label: "the link of the deleted file to go" },
  );

  for (const { remoteId } of [merged, attached]) {
    expect(await stateOf(instance, remoteId), "a scene the library still has").toEqual({
      monitored: true,
      excluded: [],
    });
  }
});
