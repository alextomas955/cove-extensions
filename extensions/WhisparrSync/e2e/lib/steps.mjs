// The steps more than one spec takes to get a run into position, and the locators more than one
// spec finds its controls with.
//
// They open a page, read a secret back, list what Cove holds, restart the worker, start a run and
// follow it to completion: the arrangement a spec needs before its own assertions begin. A copy of
// each in every spec that needs it drifts, and a drifted copy is a spec doing something slightly
// different from the one beside it for no reason anybody chose.
import { randomUUID } from "node:crypto";
import { readFileSync } from "node:fs";

import { createApiClient, expect } from "@cove-extensions/e2e";
import { attemptUntil, pollUntil } from "@cove-extensions/e2e/poll";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";

import {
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
  SECRET_QUERY_PARAMETER,
  SETTINGS_PAGE_PATH,
  SETTINGS_ROUTE,
  USER_AGENT,
  WHISPARR_ROOT,
} from "./contract.mjs";

/**
 * A client presenting what a delivering instance presents and nothing more: the pinned build's
 * agent, the shared secret where one is given, and no Cove credential - Whisparr holds none.
 *
 * The address is read through a getter rather than captured, for the reason createApiClient
 * documents: a restart re-mints the token and can republish the container on a different host port.
 *
 * @param {() => string} baseUrl
 * @param {{secret?: string, headers?: Record<string, string>}} presenting
 */
export function whisparrCaller(baseUrl, { secret, headers = {} } = {}) {
  return createApiClient(baseUrl, undefined, {
    headers: {
      "User-Agent": USER_AGENT,
      ...(secret === undefined ? {} : { [SECRET_HEADER]: secret }),
      ...headers,
    },
  });
}

/**
 * Posts one delivery to the callback as `caller`, insisting it was not refused, and answers with
 * the response.
 *
 * A diagnostic, not the evidence. A refused delivery surfacing later as a poll timeout, or as a
 * count that never moved, would name the wrong cause entirely, so a refusal is reported as one and
 * `why` says what it leaves unproven.
 */
export async function deliver(caller, body, why) {
  const delivered = await caller.post(CALLBACK_ROUTE, body);
  expect(delivered.status, `${why}: ${String(delivered.text).slice(0, 300)}`).toBeLessThan(400);
  return delivered;
}

/**
 * How long one navigation is given to render what the caller named, and how many are tried.
 *
 * The product of the two stays well inside the 180s per-test timeout in playwright.config.mjs. At
 * one minute an attempt it equalled that timeout exactly, so a page that never rendered was killed
 * by the runner one instant before the throw below, and the diagnostic naming the label, the
 * attempts and the final URL never printed.
 */
const PAGE_BUDGET_MS = 30_000;
const PAGE_ATTEMPTS = 3;

/**
 * Opens `path`, re-navigating while nothing the caller named has rendered.
 *
 * The host paints its own error boundary in place of a page whose lazily-imported chunk failed to
 * fetch, on the correct URL and indefinitely. Only a fresh navigation recovers it, and the retry is
 * bounded so a permanent failure is not turned into a hung test.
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
  { attempts = PAGE_ATTEMPTS, budgetMs = PAGE_BUDGET_MS } = {},
) {
  // Held rather than discarded: a locator that matches nothing and a chunk that never fetched both
  // time out here, and without the last failure the two are one message.
  let lastFailure = null;
  for (let attempt = 1; attempt <= attempts; attempt++) {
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
    `${label}: nothing rendered at ${baseUrl}${path} across ${String(attempts)} navigation(s) of ${String(budgetMs)}ms each; the page is now at ${page.url()}. The last attempt failed with: ${String(lastFailure?.message ?? lastFailure)}`,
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
 * Every card's own selection toggle on a list page, in DOM order.
 *
 * Matched on the anchored pair rather than on "Select item" alone. Playwright's `name` option is a
 * case-insensitive SUBSTRING match unless it is a regular expression, and "Select item" is a
 * substring of the "Deselect item" the same control renames itself to once it is selected - so the
 * plain-string locator walks back onto an already-selected card and deselects it.
 */
export const cardToggles = (page) => page.getByRole("button", { name: /^(Select|Deselect) item$/ });

const CARD_BUDGET_MS = 60_000;

/**
 * Selects the first `count` cards on a list page, addressing each by position, and reads the
 * selection back off the cards.
 *
 * Positional rather than by label, because the label a card carries depends on the state the
 * previous click left it in. A selection that did not take is otherwise indistinguishable from a
 * bulk button the host declined to render, and only one of those is the caller's subject.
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

/**
 * The panel the bulk control opens over `selected` cards.
 *
 * The panel heads itself with the product's name and the count of what is selected, and that header
 * is its accessible name.
 */
export const chooserPanel = (page, selected) =>
  page.getByRole("menu", { name: `Whisparr · ${String(selected)} selected` });

/**
 * The Missing tab's label, transcribed by hand from the manifest that advertises it.
 *
 * A spec importing the same constant the manifest declares would be asserting that a string equals
 * itself.
 */
export const MISSING_TAB_LABEL = "Missing";

/** The Missing tab, by the only name the host draws it under. */
export const missingTab = (page) => page.getByRole("tab", { name: MISSING_TAB_LABEL }).first();

/** The cards the Missing tab's grid drew. */
export const missingCards = (page) =>
  page.locator("article").filter({ has: page.locator("img, h3") });

/**
 * Any sentence the Missing tab stated in place of a grid.
 *
 * Taken from below the host's own tab strip. The tab's root carries no marker of its own, and the
 * host draws copy of its own above the strip, which a page-wide paragraph filter matches.
 */
export const statedReasons = (page) =>
  hostDetailTabs(page).locator("xpath=following::p").filter({ hasText: /\S/ });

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
    performerCount: 0,
    tagCount: 0,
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

/** What the browser reports when a bundle failed to load or a page named a component it lacks. */
const BUNDLE_LOAD_FAILURE = /SyntaxError|component not found|does not provide an export/i;

/**
 * Watches `page` for a bundle-load failure from the moment it is called, so a throw is named by
 * the spec rather than left as a blank region someone has to go and explain.
 *
 * A wrong host export name throws an ESM SyntaxError at bundle load, and the host loads every
 * extension bundle under one promise, so that one throw takes down every extension surface on the
 * page with no build failure anywhere. The browser's console is the only place it is reported.
 */
export function watchBundleErrors(page) {
  const reported = [];
  page.on("console", (message) => {
    if (message.type() === "error") reported.push(message.text());
  });
  page.on("pageerror", (failure) => {
    reported.push(String(failure));
  });
  return {
    /** Insists the browser reported no bundle-load failure since the watch began. */
    assertNone(where) {
      const failures = reported.filter((line) => BUNDLE_LOAD_FAILURE.test(line));
      expect(
        failures,
        `${where}: the browser reported a bundle-load failure: ${failures.join(" | ")}`,
      ).toEqual([]);
    },
  };
}

/** The connection card's own heading, transcribed by hand from the shipped copy. */
const CONNECTION_TITLE = "Connection";

/** The settings panel's connection card, which the connection fields are drawn inside. */
export function connectionSection(page) {
  return page
    .locator("section")
    .filter({ has: page.getByRole("heading", { name: CONNECTION_TITLE, exact: true }) });
}

/** This installation's own callback secret, read out of the address the page offers. */
export async function callbackSecret(api) {
  const status = await api.get(CALLBACK_STATUS_ROUTE);
  expect(
    status.status,
    `GET ${CALLBACK_STATUS_ROUTE} answered: ${String(status.text).slice(0, 300)}`,
  ).toBe(200);

  const secret = new URL(status.json.copyableAddress).searchParams.get(SECRET_QUERY_PARAMETER);
  expect(secret, `the copyable address carried no ${SECRET_QUERY_PARAMETER}`).toBeTruthy();
  return secret;
}

/** Every video Cove holds. */
export async function videosIn(api) {
  const listed = await api.get("/api/videos?perPage=200");
  expect(listed.status, `GET /api/videos answered: ${String(listed.text).slice(0, 300)}`).toBe(200);
  return listed.json?.items ?? [];
}

/** The file path of every video Cove holds. */
export async function videoPathsIn(api) {
  const videos = await videosIn(api);
  return videos.flatMap((video) => (video.files ?? []).map((file) => file.path).filter(Boolean));
}

/**
 * One video as Cove holds it, with its files and its identity rows.
 *
 * Each read carries its own query so it gets its own output-cache entry: the host caches this route
 * briefly, and two reads a moment apart would otherwise be one answer.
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
    for (const job of Array.isArray(answered.json) ? answered.json : []) byId.set(job.id, job);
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
 * The line a settled run reports what it did on, or undefined where it reported none, optionally
 * only a line matching `shape`.
 *
 * The run puts its line on the final progress report's sub-task, because the host's progress carries
 * no summary field of its own, so which field a reader finds it in is the host's business.
 */
export function reportedLine(status, shape) {
  return [status.subTask, status.summary].find(
    (line) =>
      typeof line === "string" && line.length > 0 && (shape === undefined || shape.test(line)),
  );
}

/**
 * The extension's stored options blob, parsed, or null while the route is not answering.
 *
 * Re-enabling the extension republishes its endpoints a moment after the request that asked for it
 * returns, so a read taken in that window is a state to poll through rather than a failure.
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

// The members the backend serializes under, PascalCase to match the C# record and pinned by the
// backend's own tests.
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

/** One root's stored refusal line, or undefined while that root has none. */
export const refusalLineFor = (refusals, root) => refusals.find((entry) => entry.Root === root);

/** Rewrites the stored options blob with `change` applied. */
export async function writeOptions(api, change) {
  const written = await api.put(`${DATA_ROUTE}/${OPTIONS_KEY}`, JSON.stringify(change));
  expect(written.status, `PUT the options key answered: ${written.text.slice(0, 300)}`).toBe(200);
}

const BACKSTOP_PASS_BUDGET_MS = 240_000;

/**
 * Stores `options` with the backstop interval at the floor, restarts the worker so a pass runs, and
 * answers with the stored options once that pass has recorded where the instance's history ends.
 *
 * The interval has no control in the settings page, so it is written through Cove's own
 * extension-data route. Driving it to the floor is what makes the backstop path reachable inside a
 * container that cannot fake a clock.
 */
export async function armBackstop(api, options, label) {
  await writeOptions(api, { ...options, BackstopIntervalSeconds: BACKSTOP_INTERVAL_FLOOR_SECONDS });
  await restartWorker(api);
  return await pollUntil(
    () => readOptions(api),
    (stored) => Boolean(storedConnection(stored)?.BackstopWatermarkUtc),
    { timeoutMs: BACKSTOP_PASS_BUDGET_MS, intervalMs: 2_000, label },
  );
}

/** Stores one upgrade behaviour, leaving the stored credential alone, and answers with what took. */
export async function chooseUpgradeBehavior(api, behavior) {
  const saved = await api.put(SETTINGS_ROUTE, { connection: null, upgradeBehavior: behavior });
  expect(saved.status, `saving the upgrade behaviour failed: ${saved.text.slice(0, 300)}`).toBe(
    200,
  );
  return saved.json?.upgradeBehavior;
}

/**
 * Stops and starts the extension, which is how a spec makes the background worker run again without
 * waiting out its interval.
 */
export async function restartWorker(api) {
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

/**
 * The delivery a real instance sent, with only what the caller names rewritten.
 *
 * Every other member stays exactly what Whisparr delivers: a body assembled by hand would exercise a
 * shape nothing sends, which is what the capture exists to prevent.
 *
 * `remoteId` replaces the identity the capture carries; `identified: false` removes it, which is how
 * a spec reaches the candidate that names no scene.
 */
export function deliveryNaming({ path, size, remoteId, identified = true }) {
  const body = JSON.parse(readFileSync(CAPTURED_DELIVERY, "utf8"));
  body.movieFile.path = path;
  body.movieFile.size = size;

  if (!identified) {
    delete body.movie.stashId;
  } else if (remoteId !== undefined) {
    body.movie.stashId = remoteId;
  }
  return body;
}

/**
 * The size of the file at `path` inside the isolated Cove `cove`, read off the file itself.
 *
 * A delivery reports a size and the extension refuses a candidate whose length disagrees, so a
 * delivery carrying a made-up size would exercise that refusal rather than the import.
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
