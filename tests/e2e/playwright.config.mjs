import { defineConfig, devices } from "@playwright/test";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";
import { readCatalog } from "../../scripts/repo-files.mjs";

const __dirname = dirname(fileURLToPath(import.meta.url));
const repoRoot = join(__dirname, "..", "..");

// Playwright refuses to run with two copies of @playwright/test, so an extension gets a project
// here and no install of its own.
const e2eProjects = readCatalog(repoRoot)
  .filter((entry) => entry.e2ePath)
  .map((entry) => ({ name: entry.e2eProject, testDir: join(repoRoot, entry.e2ePath, "tests") }));

if (e2eProjects.length === 0) {
  throw new Error("No extension in extensions/catalog.json has an e2e folder.");
}

export default defineConfig({
  // The tests of a worker share one Cove, so each names its own data and puts back what it changes.
  // A test that uninstalls the extension takes an instance of its own through
  // `isolatedHarnessFixtures`.
  fullyParallel: true,
  // A committed `.only` runs the focused test alone and still exits 0.
  forbidOnly: !!process.env.CI,
  // A worker holds a Cove and a database, and a spec on an isolated harness starts a second pair
  // beside them. The database is on tmpfs, so that peak uses RAM.
  //
  // When a runner is short of memory, the kernel kills a container. A spec then times out against a
  // host that serves nothing, which reads as a UI defect.
  workers: process.env.CI ? 2 : 6,
  retries: process.env.CI ? 1 : 0,

  // A test that passes only on a retry still fails the run. The retry shows whether the failure is
  // constant.
  failOnFlakyTests: true,
  // Long enough for a test that starts a Cove and a Whisparr of its own. `actionTimeout` and the
  // expect timeout end a test sooner when something it needs is missing.
  timeout: 300_000,
  // Below the e2e job's `timeout-minutes` in ci.yml, so that Playwright stops a hung run itself and
  // writes the report.
  globalTimeout: process.env.CI ? 38 * 60_000 : 0,

  // A cold container can take longer than Playwright's default to serve and render one of Cove's
  // lazily loaded route chunks.
  expect: { timeout: 20_000 },
  reporter: process.env.CI ? [["list"], ["github"], ["html", { open: "never" }]] : [["list"]],
  use: {
    actionTimeout: 30_000,
    trace: "retain-on-failure",
    screenshot: "only-on-failure",
    ...devices["Desktop Chrome"],
  },
  globalSetup: "./lib/global-setup.mjs",
  projects: e2eProjects,
});
