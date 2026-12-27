// Playwright fixture wiring the harness lifecycle into `test`. One harness instance per worker, not
// per test, so each test must name its own seed data uniquely or collide with its neighbours.
import { test as base, expect } from "@playwright/test";
import { startHarness } from "./harness.mjs";
import { createApiClient } from "./apiClient.mjs";

export { createApiClient };

// Playwright's own types go out from here too, because an extension's suite declares no Playwright
// dependency.
/** @typedef {import("@playwright/test").Locator} Locator */
/** @typedef {import("@playwright/test").Page} Page */
/** @typedef {ReturnType<typeof createApiClient>} ApiClient */
/** @import { PlaywrightTestArgs, PlaywrightWorkerArgs, TestType } from "@playwright/test" */

/**
 * One per-test fixture giving a test its own Cove instance with `extension` already installed, torn
 * down after the test. The caller names it, so a spec that already has an `isolatedHarness` can
 * mount this under a name of its own.
 *
 * Use it for a test that uninstalls the extension or leaves a global setting changed. The
 * worker-scoped `harness` is shared, so such a change leaks into every later test in that worker and
 * silently alters its behaviour. This costs a container boot per test.
 *
 * `env` reaches the compose invocation, so it can set any variable docker-compose.yml substitutes -
 * including one an extension reads for itself. An extension passes its own through a wrapper of its
 * own, so the value is decided once rather than at each fixture that names it.
 */
export function isolatedHarnessFixture(extension, env) {
  return [
    async ({}, use, testInfo) => {
      // The container pair exists from startHarness() onward, so every later step belongs inside the
      // try: a bootstrap or install failure would unwind past stop() and strand a Cove instance, a
      // Postgres instance and their compose network until Ryuk reaps them. Enough of those in one run
      // exhausts Docker's address pool, and the tests that then fail name neither this fixture nor
      // the one that actually broke.
      const isolatedHarness = await startHarness({ env });
      try {
        isolatedHarness.owner = await isolatedHarness.bootstrapOwner();
        await isolatedHarness.installExtension(extension);
        await use(isolatedHarness);
      } finally {
        // Repeated here for a test that drives this instance without a `page`, which is the fixture
        // that otherwise reports an unreachable host.
        await noteHostIfUnreachable(isolatedHarness.baseUrl, testInfo, "isolated host");
        await isolatedHarness.stop();
      }
    },
    { scope: "test" },
  ];
}

/**
 * The set a spec usually wants: `isolatedHarness`, with `baseUrl` and `api` pointed at that instance.
 *
 * `baseUrl` is overridden so the `page` fixture opens and diagnoses this instance. Left on the worker
 * default, either one would boot the worker's own instance, and the test would drive or report a host
 * it did not mean.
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
  // Worker-scoped, because a test-scoped option cannot be read from the worker-scoped `harness`
  // fixture that installs it. The scope also keeps Playwright from putting two extensions' files in
  // one worker, since it reuses a worker only across files whose worker fixtures match.
  extension: [undefined, { scope: "worker", option: true }],

  // Variables docker-compose.yml substitutes, such as `COVE_E2E_AUTH_ENABLED`, for the Cove this file's
  // tests share. A file that sets it gets a worker, and so a Cove, of its own.
  coveEnv: [undefined, { scope: "worker", option: true }],

  // Records the start of the budget a visit has to finish inside. Dependency-free so the
  // runner sets it up before the fixtures that boot containers.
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
        harness.owner = await harness.bootstrapOwner();
        // A spec that adds or removes an install takes `isolatedHarnessFixtures` and a container of its
        // own instead.
        if (extension) {
          await harness.installExtension(extension);
        }
        await use(harness);
      } finally {
        await harness.stop();
      }
    },
    { scope: "worker" },
  ],

  // Read per test, never held across tests: `restart()` can republish the container on a new host
  // port, so a value captured once at worker startup addresses nothing after a restart moves it.
  baseUrl: async ({ harness }, use) => {
    await use(harness.baseUrl);
  },

  page: async ({ page, baseUrl }, use, testInfo) => {
    // Two independent gates hide the real app behind Cove's first-run wizard. `bootstrapOwner()`
    // closes the missing-owner one. The other the host may raise for its own reasons on a container
    // whose library is empty, and it is suppressed only by `sessionStorage` key
    // `cove-setup-dismissed`, which an init script lands before the app's first render.
    await page.addInitScript(() => {
      sessionStorage.setItem("cove-setup-dismissed", "true");
    });
    // A page that renders nothing looks identical from a locator, so these three listeners say
    // whether a script threw, a bundle 404'd, or the app simply had not painted yet.
    //
    // Counted by text rather than collected, because the noisiest problems repeat: a host whose
    // SignalR hub is not answering yet emits the same negotiation failure while it retries, and a
    // list would spend its whole cap on those.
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
      // A navigation cancels the requests the previous document had in flight, and a visit
      // re-navigates on purpose, so this one is routine rather than a finding.
      if (failure === "net::ERR_ABORTED") return;
      noteProblem(`${request.method()} ${request.url()} failed: ${failure}`);
    });

    await page.goto(baseUrl);
    await use(page);

    // A host that died mid-run serves nothing, so every spec still to come fails as a panel that
    // never opened. That reads as a UI defect and sends the reader to the extension, which is the
    // wrong place.
    if (testInfo.status !== testInfo.expectedStatus) {
      // The host the page is on, not the one it opened: a spec that restarts its instance may have
      // been republished on another port, and `baseUrl` was read before that.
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

// Left for a visit to build and throw its own error once its wait gives up. Without it the
// wait can end exactly as the test's budget does, and the runner reports its generic timeout in
// place of the message that names the cause.
const DIAGNOSTIC_RESERVE_MS = 15_000;

/**
 * `budgetMs`, reduced to what the test has left. A fixed budget larger than the remainder does not
 * extend the test; it guarantees the runner stops the test first, and a generic timeout names none
 * of the causes the visit would have.
 *
 * Falls back to `budgetMs` when there is no clock to read (a visit made outside these
 * fixtures) or the runner has timeouts disabled.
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
  // Never zero: Playwright reads a non-positive timeout as "no timeout", so an exhausted budget
  // handed over as 0 would wait forever, which is the opposite of what it means.
  return Math.max(1, Math.min(budgetMs, left));
}

// Long enough to cross a loaded runner, short enough that a dead host does not add a further wait to
// a spec that has already failed.
const HOST_LIVENESS_TIMEOUT_MS = 5_000;

// A page that fails in a loop can emit thousands of console errors. The cap counts distinct
// problems, so a repeat never costs a slot.
const BROWSER_PROBLEM_CAP = 20;

// A render crash reaches the console, not `pageerror`. Cove's error boundary around an extension's
// component logs it with the prefix. A settings panel has no such boundary, so there the crash is
// known by a stack frame in an extension's bundle.
const EXTENSION_CRASH = /^\[Extension|\n\s+at .*\/api\/extensions\/assets\//;

/** Records the host's liveness on a failing test, and says nothing on a passing one. */
async function noteHostIfUnreachable(baseUrl, testInfo, label) {
  if (testInfo.status === testInfo.expectedStatus) return;
  const note = await describeHostIfUnreachable(baseUrl);
  if (!note) return;
  testInfo.annotations.push({ type: "infrastructure", description: `${label}: ${note}` });
  console.error(`[infrastructure] ${testInfo.title}: ${label}: ${note}`);
}

/**
 * Returns a sentence naming the host as unreachable, or null when it answers. Probed over HTTP
 * rather than through Docker: the answer is the same whether the container was killed, the port
 * went away, or the process inside stopped listening.
 */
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
 * Signs in through Cove's own login form, so the host frontend populates its auth store and every
 * later request the app makes carries a real credential.
 *
 * There is nothing to navigate to: the auth gate renders the login form in place of the app, as a
 * render branch rather than a route, so the page only has to be on the base URL already. Defaults
 * match `bootstrapOwner`'s.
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

  // The form's unmount is what confirms the app rendered in its place.
  await expect(usernameField).toHaveCount(0);

  return response.status();
}

export { expect };
