// One harness instance per worker, so each test must name its own seed data uniquely.
import { test as base, expect } from "@playwright/test";
import { startHarness, STARTUP_TIMEOUT_MS } from "./harness.mjs";
import { createApiClient } from "./apiClient.mjs";

export { createApiClient };

// Exported from here because an extension's suite declares no Playwright dependency.
/** @typedef {import("@playwright/test").Locator} Locator */
/** @typedef {import("@playwright/test").Page} Page */
/** @typedef {ReturnType<typeof createApiClient>} ApiClient */
/** @import { PlaywrightTestArgs, PlaywrightWorkerArgs, TestType } from "@playwright/test" */

/**
 * A per-test Cove instance with `extension` installed, for a test that uninstalls the extension or
 * leaves a global setting changed. It costs a container boot per test.
 *
 * `env` sets variables that docker-compose.yml substitutes.
 */
export function isolatedHarnessFixture(extension, env) {
  return [
    async ({}, use, testInfo) => {
      // The steps after the start are inside the `try`, so a failed one still stops the containers.
      const isolatedHarness = await startHarness({ env });
      try {
        await isolatedHarness.bootstrapOwner();
        await isolatedHarness.installExtension(extension);
        await use(isolatedHarness);
      } finally {
        // For a test that uses this instance without a `page`, the fixture that otherwise reports
        // it.
        await noteHostIfUnreachable(isolatedHarness.baseUrl, testInfo, "isolated host");
        await isolatedHarness.stop();
      }
    },
    { scope: "test" },
  ];
}

/**
 * `isolatedHarness`, with `baseUrl` and `api` pointed at that instance. The `page` fixture opens
 * `baseUrl`, so without the override it would start and open the worker's own Cove.
 */
export function isolatedHarnessFixtures(extension, env) {
  return {
    isolatedHarness: isolatedHarnessFixture(extension, env),
    baseUrl: async ({ isolatedHarness }, use) => {
      await use(isolatedHarness.baseUrl);
    },
    api: async ({ isolatedHarness }, use) => {
      await use(isolatedHarness.api);
    },
  };
}

/** @type {TestType<PlaywrightTestArgs & { baseUrl: string, api: ApiClient }, PlaywrightWorkerArgs>} */
export const test = base.extend({
  // Worker-scoped, because the worker-scoped `harness` fixture cannot read a test-scoped option. It
  // also keeps two extensions' files out of one worker, because Playwright reuses a worker only
  // across files whose worker fixtures match.
  extension: [undefined, { scope: "worker", option: true }],

  // Variables docker-compose.yml substitutes, such as `COVE_E2E_AUTH_ENABLED`, for the Cove this file's
  // tests share. A file that sets it gets a worker, and so a Cove, of its own.
  coveEnv: [undefined, { scope: "worker", option: true }],

  // Takes no other fixture, so it runs before the ones that boot containers.
  testClock: [
    async ({}, use) => {
      testStartedAt.set(test.info(), Date.now());
      await use();
    },
    { auto: true },
  ],

  harness: [
    async ({ extension, coveEnv }, use) => {
      const harness = await startHarness({ env: coveEnv });
      try {
        await harness.bootstrapOwner();
        if (extension) {
          await harness.installExtension(extension);
        }
        await use(harness);
      } finally {
        await harness.stop();
      }
    },
    // Each step of the start has the startup timeout as its own limit. A step must reach that first,
    // because only its error has the end of Cove's log.
    { scope: "worker", timeout: 2 * STARTUP_TIMEOUT_MS + 60_000 },
  ],

  // Read per test, because `restart()` can republish the container on a new host port.
  baseUrl: async ({ harness }, use) => {
    await use(harness.baseUrl);
  },

  page: async ({ page, baseUrl }, use, testInfo) => {
    // Cove opens its setup wizard over the app when its configuration names no library path, unless
    // this key is set before the app's first render.
    await page.addInitScript(() => {
      sessionStorage.setItem("cove-setup-dismissed", "true");
    });
    // Counted by text, because a host that is still starting repeats one problem many times.
    const browserProblems = new Map();
    const noteProblem = (text) => {
      const seen = browserProblems.get(text);
      if (seen === undefined && browserProblems.size >= BROWSER_PROBLEM_CAP) return;
      browserProblems.set(text, (seen ?? 0) + 1);
    };
    // These alone fail a passing test. Every other console error is only reported, because Cove
    // itself logs some while it starts.
    const crashes = [];
    page.on("pageerror", (error) => {
      crashes.push(`uncaught ${error.stack ?? error.message}`);
      noteProblem(`uncaught ${error.message}`);
    });
    page.on("console", (message) => {
      if (message.type() !== "error") return;
      const text = message.text();
      if (EXTENSION_CRASH.test(text)) crashes.push(text);
      noteProblem(`console.error ${text}`);
    });
    page.on("requestfailed", (request) => {
      const failure = request.failure()?.errorText ?? "unknown";
      // A navigation cancels the previous document's requests, and a visit navigates again on
      // purpose.
      if (failure === "net::ERR_ABORTED") return;
      noteProblem(`${request.method()} ${request.url()} failed: ${failure}`);
    });

    await page.goto(baseUrl);
    await use(page);

    // A host that died mid-run makes every later spec look like a UI defect.
    if (testInfo.status !== testInfo.expectedStatus) {
      // The page's own address, because a spec that restarts its instance can have moved it to
      // another port.
      const pageOrigin = URL.canParse(page.url()) ? new URL(page.url()).origin : "null";
      await noteHostIfUnreachable(pageOrigin === "null" ? baseUrl : pageOrigin, testInfo, "host");
      if (browserProblems.size > 0) {
        const rendered = [...browserProblems].map(([text, count]) =>
          count > 1 ? `${text} (x${count})` : text,
        );
        const note = `the browser reported ${browserProblems.size} distinct problem(s) on this page: ${rendered.join(" | ")}`;
        testInfo.annotations.push({ type: "browser", description: note });
        console.error(`[browser] ${testInfo.title}: ${note}`);
      }
    }

    expect(crashes, "the page raised an uncaught error or an extension crashed").toEqual([]);
  },

  api: async ({ harness }, use) => {
    await use(harness.api);
  },
});

const testStartedAt = new WeakMap();

// Time for a visit to throw its own error, which names the cause, before the runner's generic
// timeout.
const DIAGNOSTIC_RESERVE_MS = 15_000;

/**
 * `budgetMs`, reduced to what the test has left, so that a visit fails with its own message before
 * the runner stops the test. Unchanged outside these fixtures, or when the test has no timeout.
 */
export function remainingVisitBudgetMs(budgetMs) {
  let info;
  try {
    info = test.info();
  } catch {
    return budgetMs;
  }
  const startedAt = testStartedAt.get(info);
  if (startedAt === undefined || !info.timeout) return budgetMs;
  const left = info.timeout - (Date.now() - startedAt) - DIAGNOSTIC_RESERVE_MS;
  // Playwright reads a timeout of zero as no timeout.
  return Math.max(1, Math.min(budgetMs, left));
}

const HOST_LIVENESS_TIMEOUT_MS = 5_000;

// Distinct problems, so a repeat does not use a place.
const BROWSER_PROBLEM_CAP = 20;

// A render crash reaches the console, not `pageerror`. Cove's error boundary around an extension's
// component logs it with the prefix. A settings panel has no such boundary, so there the crash is
// known by a stack frame in an extension's bundle.
const EXTENSION_CRASH = /^\[Extension|\n\s+at .*\/api\/extensions\/assets\//;

/** Does nothing on a passing test. */
async function noteHostIfUnreachable(baseUrl, testInfo, label) {
  if (testInfo.status === testInfo.expectedStatus) return;
  const note = await describeHostIfUnreachable(baseUrl);
  if (!note) return;
  testInfo.annotations.push({ type: "infrastructure", description: `${label}: ${note}` });
  console.error(`[infrastructure] ${testInfo.title}: ${label}: ${note}`);
}

/** A sentence that says why the host is unreachable, or null when it answers. */
async function describeHostIfUnreachable(baseUrl) {
  try {
    const response = await fetch(`${baseUrl}/health`, {
      signal: AbortSignal.timeout(HOST_LIVENESS_TIMEOUT_MS),
    });
    if (response.ok) return null;
    return `the Cove host answered ${response.status} at ${baseUrl}/health, so this failure is the host's, not the extension's`;
  } catch (error) {
    return `the Cove host did not answer at ${baseUrl}/health (${error instanceof Error ? error.message : String(error)}) - it stopped during the run, so this failure is infrastructure rather than a defect in the page under test`;
  }
}

/**
 * Signs in through Cove's own login form, so that every later request of the page carries a real
 * credential.
 *
 * Cove draws the form in place of the app and not at an address, so the page must already be on the
 * base URL. The defaults match `bootstrapOwner`'s.
 */
export async function loginThroughUi(
  page,
  { username = "e2e-owner", password = "E2eTestPassword123!" } = {},
) {
  const responsePromise = page.waitForResponse(
    (res) => new URL(res.url()).pathname === "/api/auth/login",
    { timeout: 30_000 },
  );

  const usernameField = page.getByLabel("Username", { exact: true });
  await usernameField.fill(username);
  await page.getByLabel("Password", { exact: true }).fill(password);
  await page.getByRole("button", { name: "Sign in", exact: true }).click();

  const response = await responsePromise;
  expect(
    response.status(),
    `POST /api/auth/login answered ${response.status()} - the browser is not authenticated, so anything asserted after this would be measuring the wrong thing`,
  ).toBe(200);

  // Cove removes the form when the app renders in its place.
  await expect(usernameField).toHaveCount(0);

  return response.status();
}

export { expect };
