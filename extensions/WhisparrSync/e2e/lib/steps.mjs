// The steps and locators more than one spec uses.
import { randomUUID } from "node:crypto";
import { readFileSync } from "node:fs";

import { createApiClient, expect } from "@cove-extensions/e2e";
import { attemptUntil } from "@cove-extensions/e2e/poll";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";

import {
  selectionPanelName,
  SETUP_CHECK_AGAIN,
  WHISPARR_MONITORED,
} from "../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  BACKSTOP_INTERVAL_FLOOR_SECONDS,
  CALLBACK_ROUTE,
  CALLBACK_STATUS_ROUTE,
  CAPTURED_DELIVERY,
  COVE_ROOT,
  DATA_ROUTE,
  DISABLE_ROUTE,
  ENABLE_ROUTE,
  extensionRoute,
  OPTIONS_KEY,
  SECRET_HEADER,
  SETTINGS_PAGE_PATH,
  SETTINGS_ROUTE,
  USER_AGENT,
  WHISPARR_ROOT,
} from "./contract.mjs";

/**
 * A client presenting what a delivering instance presents and nothing more: the pinned build's
 * agent, the shared secret where one is given, and no Cove credential, because Whisparr holds none.
 *
 * @param {() => string} baseUrl - read per request, because a restart can republish the container on
 *   a different host port
 * @param {{secret?: string}} presenting
 */
export function whisparrCaller(baseUrl, { secret } = {}) {
  return createApiClient(baseUrl, undefined, {
    headers: {
      "User-Agent": USER_AGENT,
      ...(secret === undefined ? {} : { [SECRET_HEADER]: secret }),
    },
  });
}

/**
 * Posts one delivery to the callback as `caller`, insisting it was not refused, and answers with
 * the response. `why` says what a refusal leaves unproven.
 */
export async function deliver(caller, body, why) {
  const delivered = await caller.post(CALLBACK_ROUTE, body);
  expect(delivered.status, `${why}: ${String(delivered.text).slice(0, 300)}`).toBeLessThan(400);
  return delivered;
}

const PAGE_BUDGET_MS = 30_000;
const PAGE_ATTEMPTS = 3;

/**
 * Opens `path`, re-navigating while nothing the caller named has rendered.
 *
 * The host paints its own error boundary in place of a page whose lazily-imported chunk failed to
 * fetch, on the correct URL and indefinitely. Only a fresh navigation recovers it.
 *
 * @param {object} present - a locator for something the loaded page must draw
 * @param {string} label - what the caller was opening, named in the failure
 */
export async function visit(
  page,
  baseUrl,
  path,
  present,
  label,
  { budgetMs = PAGE_BUDGET_MS } = {},
) {
  let lastFailure = null;
  for (let attempt = 1; attempt <= PAGE_ATTEMPTS; attempt++) {
    await page.goto(`${baseUrl}${path}`);
    const rendered = await present
      .waitFor({ state: "visible", timeout: budgetMs })
      .then(() => true)
      .catch((failure) => {
        lastFailure = failure;
        return false;
      });
    if (rendered) return;
  }
  throw new Error(
    `${label}: nothing rendered at ${baseUrl}${path} across ${String(PAGE_ATTEMPTS)} navigations of ${String(budgetMs)}ms each; the page is now at ${page.url()}. The last attempt failed with: ${String(lastFailure?.message ?? lastFailure)}`,
  );
}

const SETUP_BUDGET_MS = 60_000;

/**
 * Presses Check again on the settings page and answers the fresh setup reading the browser
 * received. The page is left open on the checklist, which shows that reading.
 */
export async function checkSetupAgain(page, baseUrl) {
  const control = page.getByRole("button", { name: SETUP_CHECK_AGAIN, exact: true });
  await visit(page, baseUrl, SETTINGS_PAGE_PATH, control, "the settings page");
  await expect(control, "the setup checklist offers no Check again control").toBeEnabled({
    timeout: SETUP_BUDGET_MS,
  });

  const answered = page.waitForResponse(
    (response) =>
      new URL(response.url()).pathname.endsWith("/setup/check") &&
      response.request().method() === "POST",
    { timeout: SETUP_BUDGET_MS },
  );
  await control.click();
  const response = await answered;
  expect(response.status(), "the fresh setup check did not answer 200").toBe(200);
  return await response.json();
}

/** Cove's own primary action on either detail page. */
export const hostEditButton = (page) => page.getByRole("button", { name: "Edit", exact: true });

/** The host's own detail-tab strip, which tells a page that has rendered from one still loading. */
export const hostDetailTabs = (page) => page.getByRole("tablist").first();

/** The menu a monitored entity's control opens. */
export const monitoredMenu = (page) => page.getByRole("menu", { name: WHISPARR_MONITORED });

/**
 * Every card's own selection toggle on a list page, in DOM order. A selected card's control is
 * renamed to "Deselect item", which a plain-string "Select item" also matches.
 */
export const cardToggles = (page) => page.getByRole("button", { name: /^(Select|Deselect) item$/ });

const CARD_BUDGET_MS = 60_000;

/**
 * Selects the first `count` cards on a list page, addressing each by position, and reads the
 * selection back off the cards.
 *
 * `onlyCards` also insists the page holds exactly `count` cards, for a caller whose list holds
 * nothing but what it seeded.
 */
export async function selectFirstCards(page, count, where, { onlyCards = false } = {}) {
  const toggles = cardToggles(page);
  await expect(
    toggles.first(),
    `${where}: no selectable card rendered within ${String(CARD_BUDGET_MS)}ms, so nothing could be selected`,
  ).toBeVisible({ timeout: CARD_BUDGET_MS });
  if (onlyCards) {
    await expect(
      toggles,
      `${where}: the page does not hold the ${String(count)} cards that were seeded`,
    ).toHaveCount(count);
  }

  for (let index = 0; index < count; index++) {
    await toggles.nth(index).click();
  }

  await expect(
    page.getByRole("button", { name: "Deselect item", exact: true }),
    `${where}: the cards do not report ${String(count)} selected after ${String(count)} click(s), so the selection the caller needs never happened`,
  ).toHaveCount(count);
}

/** The panel the bulk control opens over `selected` cards, by its accessible name. */
export const chooserPanel = (page, selected) =>
  page.getByRole("menu", { name: selectionPanelName(selected), exact: true });

/** Confirms the host's confirmation dialog, whose confirm button carries the action's own label. */
export const confirmAction = (page, label) =>
  page.getByRole("dialog").getByRole("button", { name: label, exact: true }).click();

/** The Missing tab, by the label the manifest advertises it under. */
export const missingTab = (page) => page.getByRole("tab", { name: "Missing" }).first();

/** The cards the Missing tab's grid drew. */
export const missingCards = (page) =>
  page.locator("article").filter({ has: page.locator("img, h3") });

/**
 * One scene card in the shape the Missing tab's page route answers, with `overrides` applied.
 *
 * Every member `MissingCard` declares in `wire/openapi.json` is present. A member left out reads as
 * undefined in the bundle, which is a state the server never produces.
 */
export function missingCard(overrides = {}) {
  return {
    providerSceneId: randomUUID(),
    title: "A scene the library does not hold",
    releaseDate: "2019-04-02",
    coverUrl: null,
    sceneUrl: null,
    studioName: "A studio",
    description: null,
    performers: [],
    tags: [],
    state: "notAdded",
    ...overrides,
  };
}

/**
 * One page in the shape the Missing tab's page route answers, with `overrides` applied: a single
 * page holding the cards it is given.
 *
 * Every member `MissingPageView` declares in `wire/openapi.json` is present, for the reason
 * `missingCard` gives.
 */
export function missingPage(overrides = {}) {
  const cards = overrides.cards ?? [];
  return {
    cards,
    catalogueSize: cards.length,
    sizeIsLowerBound: false,
    instanceCatalogueCount: 0,
    providerCatalogueCount: null,
    excludedCount: 0,
    unmatchedVideos: null,
    page: 1,
    perPage: 40,
    lastPage: 1,
    rangeFrom: 1,
    rangeTo: cards.length,
    refusal: "none",
    facets: [],
    sorts: [],
    sortInForce: null,
    providerName: null,
    ...overrides,
  };
}

/** This installation's own callback secret, as the page offers it for a webhook's header. */
export async function callbackSecret(api) {
  const status = await api.get(CALLBACK_STATUS_ROUTE);
  expect(
    status.status,
    `GET ${CALLBACK_STATUS_ROUTE} answered: ${String(status.text).slice(0, 300)}`,
  ).toBe(200);

  const secret = status.json.secret;
  expect(secret, "the callback status carried no secret").toBeTruthy();
  return secret;
}

/** Every video Cove holds. A unique query keeps the host from answering with a cached list. */
export async function videosIn(api) {
  const listed = await api.get(`/api/videos?perPage=200&_=${randomUUID()}`);
  expect(listed.status, `GET /api/videos answered: ${String(listed.text).slice(0, 300)}`).toBe(200);
  return listed.json?.items ?? [];
}

/** The file path of every video Cove holds. */
export async function videoPathsIn(api) {
  const videos = await videosIn(api);
  return videos.flatMap((video) => (video.files ?? []).map((file) => file.path).filter(Boolean));
}

/**
 * One video as Cove holds it, with its files and its identity rows. A unique query keeps the host
 * from answering with a cached copy.
 */
export async function videoDetail(api, id) {
  const held = await api.get(`/api/videos/${String(id)}?_=${randomUUID()}`);
  expect(held.status, `GET /api/videos/${String(id)} answered: ${held.text.slice(0, 300)}`).toBe(
    200,
  );
  return held.json;
}

/** Where Cove holds the one file of a video, read off the host rather than assumed. */
export async function fileOf(api, videoId) {
  const file = ((await videoDetail(api, videoId)).files ?? [])[0];
  expect(file?.id, `Cove holds no file for video ${String(videoId)}`).toBeTruthy();
  return file;
}

// The host's own job surfaces. A finished job moves off the first onto the second.
const HOST_JOBS = "/api/jobs";
const HOST_JOB_HISTORY = "/api/jobs/history";

/**
 * Every job the host's own drawer holds, running or finished, each once.
 *
 * The running list is read before the history, so a job finishing between the two reads is on one
 * of them at least. It can then be on both, and the later read's entry is the one kept.
 */
export async function hostJobs(api) {
  const byId = new Map();
  for (const route of [HOST_JOBS, HOST_JOB_HISTORY]) {
    const answered = await api.get(route);
    expect(answered.status, `GET ${route}: ${String(answered.text).slice(0, 300)}`).toBe(200);
    for (const job of answered.json) byId.set(job.id, job);
  }
  return [...byId.values()];
}

const JOB_BUDGET_MS = 120_000;
const LIBRARY_RUN_BUDGET_MS = 240_000;
const SETTLED_JOB_STATES = ["completed", "failed", "cancelled"];

/**
 * Follows one enqueued run through the extension's own status route until it settles, and insists
 * it completed without a fault.
 */
export async function followJob(api, jobId, label, { timeoutMs = JOB_BUDGET_MS } = {}) {
  const { settled, value, note } = await attemptUntil(
    async (_signal, record) => {
      const status = await api.get(extensionRoute(`job-status/${String(jobId)}`));
      record(`${String(status.status)} with state ${String(status.json?.status ?? "absent")}`);
      return SETTLED_JOB_STATES.includes(status.json?.status) ? { value: status.json } : null;
    },
    { timeoutMs, intervalMs: 1_000, label },
  );
  expect(
    settled,
    `${label} never settled within ${String(timeoutMs)}ms; its status route last answered ${note}`,
  ).toBe(true);
  expect(value.error ?? null, `${label} faulted: ${String(value.error)}`).toBeNull();
  expect(value.status, `${label} did not complete: ${JSON.stringify(value)}`).toBe("completed");
  return value;
}

/** Starts Link my files on one studio and follows it to a completed state. */
export async function linkMyFiles(api, studio, label) {
  const started = await api.post(
    extensionRoute(`entity/studio/${String(studio.id)}/reflect-owned`),
  );
  expect(
    started.json?.refusal ?? "absent",
    `${label} refused before it started: ${String(started.text).slice(0, 300)}`,
  ).toBe("none");
  return await followJob(api, started.json.jobId, label);
}

/** Starts the library run over the whole library and follows it to a completed state. */
export async function runLibrary(api, label) {
  const started = await api.post(extensionRoute("sync/run"), { alsoMonitor: false });
  expect(
    started.json?.refusal ?? "none",
    `${label} refused before it started: ${String(started.text).slice(0, 300)}`,
  ).toBe("none");
  return await followJob(api, started.json?.jobId, label, { timeoutMs: LIBRARY_RUN_BUDGET_MS });
}

/**
 * The extension's stored options blob, parsed, or null while the route is not answering: re-enabling
 * the extension republishes its endpoints a moment after the request that asked for it returns.
 */
export async function readOptions(api) {
  const data = await api.get(DATA_ROUTE);
  return data.status === 200 ? JSON.parse(data.json?.[OPTIONS_KEY] ?? "{}") : null;
}

/** The stored options blob, insisting the route answers. */
export async function storedOptions(api) {
  const options = await readOptions(api);
  expect(
    options,
    `GET ${DATA_ROUTE} did not answer with the extension's stored data`,
  ).not.toBeNull();
  return options;
}

// PascalCase, because the backend stores the blob in the spelling of its C# record.
const REFUSALS = "ImportRefusals";
const INSTANCE_SETTINGS = "InstanceSettings";
const CONNECTION = "Connection";

/** The stored instance settings, which every saved blob carries. */
export function instanceSettings(options) {
  return options?.[INSTANCE_SETTINGS];
}

/** The stored connection, which carries the backstop mark, or undefined before one is saved. */
export function storedConnection(options) {
  return options?.[CONNECTION];
}

/** The refusal aggregate the extension has stored, read through Cove's own bulk data route. */
export async function importRefusals(api) {
  return instanceSettings(await storedOptions(api))[REFUSALS] ?? [];
}

/** Rewrites the stored options blob with `change` applied. */
async function writeOptions(api, change) {
  const written = await api.put(`${DATA_ROUTE}/${OPTIONS_KEY}`, JSON.stringify(change));
  expect(written.status, `PUT the options key answered: ${written.text.slice(0, 300)}`).toBe(200);
}

/**
 * Stores `options` with the backstop interval at the floor and restarts the worker, so passes run
 * from now on at the shortest interval.
 *
 * The settings page has no control for the interval, so it is written through Cove's own
 * extension-data route.
 */
export async function armBackstop(api, options) {
  await writeOptions(api, { ...options, BackstopIntervalSeconds: BACKSTOP_INTERVAL_FLOOR_SECONDS });
  await restartWorker(api);
}

/** Stores one upgrade behaviour, leaving the stored credential alone, and answers with what took. */
export async function chooseUpgradeBehavior(api, behavior) {
  const saved = await api.put(SETTINGS_ROUTE, { connection: null, upgradeBehavior: behavior });
  expect(saved.status, `saving the upgrade behaviour failed: ${saved.text.slice(0, 300)}`).toBe(
    200,
  );
  return saved.json?.upgradeBehavior;
}

/** Stops and starts the extension, which makes the background worker run again. */
async function restartWorker(api) {
  const disabled = await api.post(DISABLE_ROUTE);
  expect(
    disabled.status,
    `POST ${DISABLE_ROUTE} answered: ${String(disabled.text).slice(0, 300)}`,
  ).toBe(200);
  const enabled = await api.post(ENABLE_ROUTE);
  expect(
    enabled.status,
    `POST ${ENABLE_ROUTE} answered: ${String(enabled.text).slice(0, 300)}`,
  ).toBe(200);
}

/** The delivery a real instance sent, naming the file at `path`. */
export function deliveryNaming({ path, size }) {
  const body = JSON.parse(readFileSync(CAPTURED_DELIVERY, "utf8"));
  body.movieFile.path = path;
  body.movieFile.size = size;
  return body;
}

/**
 * The size of the file at `path` inside the isolated Cove `cove`. The extension refuses a delivery
 * whose reported size disagrees with the file.
 */
export async function sizeOnDisk(cove, path) {
  const { output } = await cove.exec(["stat", "-c", "%s", path]);
  const size = Number(output.trim());
  expect(Number.isInteger(size) && size > 0, `stat reported ${output.trim()} for ${path}`).toBe(
    true,
  );
  return size;
}

/**
 * Places one file under the Cove root and answers with its path below the root, the path a
 * delivery reports for it, its path in Cove and its size on disk.
 */
export async function placeForDelivery(cove) {
  const tail = `whisparr/${randomUUID()}.mp4`;
  const covePath = await placeVideoUnregistered({
    container: cove.container,
    destPath: `${COVE_ROOT}/${tail}`,
  });
  return {
    tail,
    reportedPath: `${WHISPARR_ROOT}/${tail}`,
    covePath,
    size: await sizeOnDisk(cove, covePath),
  };
}

/** The scene identifier the captured delivery names. */
export function deliveredRemoteId() {
  const body = JSON.parse(readFileSync(CAPTURED_DELIVERY, "utf8"));
  return String(body.movie.stashId);
}
