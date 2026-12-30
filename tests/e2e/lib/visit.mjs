import { expect, remainingVisitBudgetMs } from "./fixtures.mjs";
import { OWNER } from "./harness.mjs";

/** @import { Locator, Page } from "./fixtures.mjs" */

// Covers the first navigation of a run, which pays the app's cold start.
const VISIT_BUDGET_MS = 120_000;

const MAX_RELOADS = 3;

// Cove loads each page as a chunk. When that fetch fails, Cove shows this text in place of the page
// until the next navigation.
const CHUNK_FAILURE_TEXT = /Failed to fetch dynamically imported module/;

// Chromium drops a navigation when a network interface of the machine changes, which a container that
// starts or stops can cause.
const NETWORK_CHANGED = "net::ERR_NETWORK_CHANGED";

/**
 * Opens `url` and waits until `ready` is visible.
 *
 * It navigates again only when Cove itself failed to load the page, or when the machine's network
 * changed under the navigation. A page that stays blank fails the visit, because a user would see
 * that blank page too.
 *
 * @param {Page} page
 * @param {string} url
 * @param {Locator} ready - something only the loaded page draws
 * @param {string} label - what the caller opens, named in the failure
 */
export async function visit(page, url, ready, label) {
  const deadline = Date.now() + remainingVisitBudgetMs(VISIT_BUDGET_MS);
  const { pathname } = new URL(url);
  const causes = [];
  for (;;) {
    if (causes.length > MAX_RELOADS) throw await visitError(page, url, label, causes);
    try {
      await page.goto(url);
    } catch (error) {
      if (!error.message.includes(NETWORK_CHANGED)) throw error;
      causes.push("the machine's network changed during the navigation");
      continue;
    }
    // Playwright reads a timeout of zero as no timeout.
    const timeout = Math.max(1, deadline - Date.now());
    const signals = [
      ready.waitFor({ state: "visible", timeout }).then(() => "ready"),
      page
        .getByText(CHUNK_FAILURE_TEXT)
        .waitFor({ state: "visible", timeout })
        .then(() => "Cove failed to fetch the page's chunk"),
    ];
    if (pathname.startsWith("/settings/")) {
      // An extension's settings address is unknown to Cove until the extensions are loaded. When that
      // load fails, Cove opens one of its own tabs and changes the address.
      signals.push(
        page
          .waitForURL((visited) => !visited.pathname.startsWith(pathname), { timeout })
          .then(() => "Cove sent the settings address to one of its own tabs"),
      );
    }

    let outcome;
    try {
      outcome = await Promise.any(signals);
    } catch (error) {
      throw await visitError(page, url, label, causes, error.errors[0]);
    }
    if (outcome === "ready") return;
    causes.push(outcome);
  }
}

/**
 * Opens Cove and signs in through its own login form, as the owner or as the given account, so that
 * every later request of the page carries a real credential.
 *
 * @param {Page} page
 * @param {string} baseUrl
 */
export async function loginThroughUi(page, baseUrl, { username, password } = OWNER) {
  const usernameField = page.getByLabel("Username", { exact: true });
  await visit(page, baseUrl, usernameField, "Cove's login form");

  const responsePromise = page.waitForResponse(
    (res) => new URL(res.url()).pathname === "/api/auth/login",
  );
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
}

async function visitError(page, url, label, causes, cause) {
  const earlier = causes.length > 0 ? ` Before that: ${causes.join("; ")}.` : "";
  return new Error(
    `${label} did not render at ${url}. The page is now at ${page.url()}, and its headings read: ${await renderedHeadings(page)}.${earlier}`,
    { cause },
  );
}

// Never throws, because an error here would replace the visit's own.
async function renderedHeadings(page) {
  try {
    const headings = (await page.getByRole("heading").allInnerTexts()).map((text) => text.trim());
    return headings.filter(Boolean).slice(0, 6).join(" | ") || "(none)";
  } catch (error) {
    return `(unreadable: ${error.message})`;
  }
}
