// Each state is checked in Whisparr as well as on the tab, so a tab that only draws what a press
// asked for fails.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { visit } from "@cove-extensions/e2e/visit";

import { test } from "../../lib/connected-fixture.mjs";
import { STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { hostDetailTabs, whisparrTab } from "../../lib/page-steps.mjs";
import { sceneIdOf, unknownSceneId } from "../../lib/provider-stub.mjs";
import {
  commandNamesWhenIdle,
  declaredSceneIdentifier,
  fileRowsAfter,
  instanceRead,
  profilesBeside,
  sceneResource,
  searching,
} from "../../lib/whisparr-instance.mjs";
import { seedCoveVideo, seedScene } from "../../lib/whisparr-sync-fixtures.mjs";

// Typed by hand, because the wording is asserted.
const MONITORED = "Monitored";
const UNMONITORED = "Unmonitored";
const NOT_ADDED = "Not added";
const EXCLUDED = "Excluded";
const ADD = "Add to Whisparr";
const MONITOR = "Monitor";
const UNMONITOR = "Unmonitor";
const SEARCH = "Search";
const EXCLUDE = "Exclude";
const EXCLUDE_CAPTION = /Also unmonitors the scene\.$/;
const REMOVE_EXCLUSION = "Remove exclusion";
const INSTANCE_REFUSED =
  "Whisparr refused the change, so nothing was changed. The reason is in Whisparr's System → Log Files.";
const SEARCH_IS_WITH_WHISPARR = "Whisparr is searching for this scene.";
const LINK_MY_FILE = "Link my file";
const FILE_NOTICE_TITLE = "Whisparr does not have your file";
// The run's own summary counts the file it linked.
const LINK_RESULT = /\b1 file linked\b/;

// Exact, because a disabled control carries its reason in its name. Inside the detail sidebar,
// because Cove's header has a Search button of its own on every page.
const sceneControl = (page, name) =>
  page.getByTestId("media-detail-layout-sidebar").getByRole("button", { name, exact: true });

async function openSceneTab(page, baseUrl, videoId) {
  await visit(page, `${baseUrl}/video/${String(videoId)}`, hostDetailTabs(page), "the video page");
  await whisparrTab(page).click();
}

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
  ).toBeVisible();
}

async function instanceLogged(api, text) {
  await pollUntil(
    () =>
      instanceRead(
        api,
        "/api/v5/log?page=1&pageSize=100&sortKey=time&sortDirection=descending",
        "log page",
        (json) => Array.isArray(json?.records),
      ),
    ({ records }) => records.some(({ message }) => message.includes(text)),
    { timeoutMs: 30_000, label: `Whisparr's log to say "${text}"` },
  );
}

// The stored number of a failed download in Whisparr's history.
const DOWNLOAD_FAILED = 4;

/** The member paths at which two resources differ. */
function differingPaths(before, after, path = "") {
  const shape = (value) => {
    if (value === null) return "null";
    return Array.isArray(value) ? "array" : typeof value;
  };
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
 * Whisparr runs one command that needs the disk at a time, so an import queued behind this scan
 * waits for it. The file scanned is a named pipe, and opening one blocks until something writes to
 * it. The pipe is named for a scene of its own, because the scan opens only a file it can match.
 *
 * @returns ends the scan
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
  test.use({ stashdbStub: true });

  test("add, monitor, search, unmonitor and exclude act on the instance", async ({
    page,
    baseUrl,
    connected,
  }) => {
    const { api: coveApi, instance, run, whisparr } = connected;

    await test.step("add", async () => {
      const absent = await seedScene(coveApi, "Absent");
      await openSceneTab(page, baseUrl, absent.id);
      await expectState(page, instance, absent.remoteId, NOT_ADDED);
      await sceneControl(page, ADD).click();
      await expect(sceneControl(page, MONITOR)).toBeVisible();
      await expectState(page, instance, absent.remoteId, UNMONITORED);
    });

    await test.step("an add of a scene that Whisparr's metadata source does not know", async () => {
      const remoteId = unknownSceneId(run);
      const unknown = await seedCoveVideo(coveApi, {
        title: `Unknown ${run}`,
        remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
      });
      await openSceneTab(page, baseUrl, unknown.id);
      await sceneControl(page, ADD).click();
      await expect(page.getByText(INSTANCE_REFUSED)).toBeVisible();
      // A press refused for another reason leaves no such line in Whisparr's log.
      await instanceLogged(instance, `${remoteId} was not found`);
      await expectState(page, instance, remoteId, NOT_ADDED);
    });

    await test.step("one add of a scene older than the date its studio is monitored from", async () => {
      const studioId = `cove-e2e-dated-studio-${run}`;
      await whisparr.seedEntity({
        kind: "studio",
        foreignId: studioId,
        title: `Cove E2E Dated Studio ${run}`,
        afterDate: "2021-01-01",
      });
      const remoteId = sceneIdOf(studioId);
      const older = await seedCoveVideo(coveApi, {
        title: `Older ${run}`,
        remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
      });
      await openSceneTab(page, baseUrl, older.id);
      await expectState(page, instance, remoteId, NOT_ADDED);
      await sceneControl(page, ADD).click();
      await expect(sceneControl(page, MONITOR)).toBeVisible();
      // Without this line Whisparr took the first request, and the press had no refusal to get past.
      await instanceLogged(instance, "Studio After Date: [");
      await expectState(page, instance, remoteId, UNMONITORED);
    });

    const { id, remoteId } = await seedScene(coveApi, "Held", { whisparr, monitored: false });
    await openSceneTab(page, baseUrl, id);
    await expectState(page, instance, remoteId, UNMONITORED);

    await test.step("change the quality profile, which leaves every other field alone", async () => {
      const before = await sceneResource(instance, remoteId);
      const { current, other } = await profilesBeside(instance, before.qualityProfileId);
      await sceneControl(page, `Quality profile: ${current.name}. Change`).click();
      const panel = page.getByRole("menu", { name: "Quality profile", exact: true });
      await panel.getByRole("menuitemradio", { name: other.name, exact: true }).click();
      await expect(sceneControl(page, `Quality profile: ${other.name}. Change`)).toBeVisible();
      const after = await sceneResource(instance, remoteId);
      expect(after.qualityProfileId).toBe(other.id);
      expect(differingPaths(before, after)).toEqual(["qualityProfileId"]);
    });

    await test.step("monitor, which leaves every other field alone", async () => {
      const before = await sceneResource(instance, remoteId);
      await sceneControl(page, MONITOR).click();
      await expect(sceneControl(page, UNMONITOR)).toBeVisible();
      await expectState(page, instance, remoteId, MONITORED);
      expect(differingPaths(before, await sceneResource(instance, remoteId))).toEqual([
        "monitored",
      ]);
    });

    await test.step("search", async () => {
      expect(
        searching(await commandNamesWhenIdle(instance)),
        "an add or Monitor started a search",
      ).toEqual([]);
      await sceneControl(page, SEARCH).click();
      await expect(page.getByText(SEARCH_IS_WITH_WHISPARR)).toBeVisible();
      expect(
        searching(await commandNamesWhenIdle(instance)),
        "one press did not start exactly one search",
      ).toHaveLength(1);
    });

    await test.step("unmonitor", async () => {
      await sceneControl(page, UNMONITOR).click();
      await expect(sceneControl(page, MONITOR)).toBeVisible();
      await expectState(page, instance, remoteId, UNMONITORED);
    });

    await test.step("exclude a monitored scene, then remove the exclusion", async () => {
      await sceneControl(page, MONITOR).click();
      await expect(sceneControl(page, UNMONITOR)).toBeVisible();
      await expect(page.getByText(EXCLUDE_CAPTION)).toBeVisible();

      await sceneControl(page, EXCLUDE).click();
      await expect(sceneControl(page, REMOVE_EXCLUSION)).toBeVisible();
      await expectState(page, instance, remoteId, EXCLUDED);
      expect(
        (await sceneResource(instance, remoteId)).monitored,
        "the instance still monitors the excluded scene",
      ).toBe(false);

      await sceneControl(page, REMOVE_EXCLUSION).click();
      await expect(sceneControl(page, EXCLUDE)).toBeVisible();
      await expectState(page, instance, remoteId, UNMONITORED);
    });
  });

  // The failure is the newest event of the whole instance, so a read of anything but the history of the
  // scene shows it on both pages.
  test("a failed download is shown on the page of its own scene and on no other", async ({
    page,
    baseUrl,
    connected,
  }) => {
    const { api: coveApi, instance, run, whisparr } = connected;
    const reason = "Unpacking failed";
    await whisparr.seedHistory({
      count: 1,
      eventTypes: [DOWNLOAD_FAILED],
      data: [{ Message: reason }],
    });
    const failed = await seedCoveVideo(coveApi, {
      title: `Failed ${run}`,
      remoteIds: [
        { endpoint: STASHDB_ENDPOINT, remoteId: await declaredSceneIdentifier(instance) },
      ],
    });
    const other = await seedScene(coveApi, "Other", { whisparr, monitored: false });

    await openSceneTab(page, baseUrl, failed.id);
    await expect(page.getByText(reason)).toBeVisible();

    await openSceneTab(page, baseUrl, other.id);
    await expectState(page, instance, other.remoteId, UNMONITORED);
    await expect(page.getByText(reason)).toHaveCount(0);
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
      ).toBeVisible();

      const readAfterRun = page.waitForResponse((response) =>
        new URL(response.url()).pathname.endsWith(`/scene/${String(owned.video.id)}`),
      );
      await sceneControl(page, LINK_MY_FILE).click();
      const result = page.getByRole("status").filter({ hasText: LINK_RESULT });
      await expect(result, "the run did not report that it finished").toBeVisible();

      // The run queues the import and ends without waiting for it, so only a later read can find the
      // file.
      expect(
        (await (await readAfterRun).json()).coveFileNotInWhisparr,
        "the read after the run already says that Whisparr has the file",
      ).toBe(true);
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
      ).toHaveCount(0);
      await expect(sceneControl(page, LINK_MY_FILE)).toHaveCount(0);

      // The line belongs to the press, so a page that reloaded would have lost it.
      await expect(result, "the run's result line went away with the notice").toBeVisible();
    });
  });
});
