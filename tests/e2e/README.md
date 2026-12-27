# Cove Extensions - Shared E2E Test Harness

Reusable end-to-end test infrastructure for any extension in this monorepo. It brings up a real,
isolated, official Cove instance in Docker, installs your extension's built output into it, and
lets you drive it over plain HTTP and/or a real browser (Playwright) - no local native Cove
install required, and no state shared between test runs. Tests run in parallel by default.

## Why not test against my local Cove dev instance?

Because it isn't reproducible: it depends on whatever's currently in your `%LOCALAPPDATA%\cove`
(or `COVE_HOME`), it can't run in CI, and a bad test could corrupt data you care about. This
harness always starts from the official `ghcr.io/yourcove/cove-app` image with an empty database,
so every run starts from the same clean state and touches nothing on your machine.

## Prerequisites

- Docker (Docker Desktop on Windows/macOS, or native Docker on Linux) - running, with the daemon
  reachable from your shell.
- Node.js at the version the root `package.json` pins for Volta, and npm (already required elsewhere
  in this repo).
- The .NET SDK this repo builds with - `npm test` publishes each extension before the browser starts,
  and that is a `dotnet publish`.

No host-specific Docker configuration is required - the harness uploads the extension to Cove over
HTTP and copies media into the running container, so nothing is bind-mounted from the host. This means
it works the same on any machine and any CI runner, regardless of which drives/folders that machine's
Docker is configured to share.

## Quick start

```sh
npm install                       # run at the repo root - sets up the workspaces
cd tests/e2e
npm run install:browsers          # one-time browser download, at the version the lockfile pins
npm test
```

That's it - `npm test` runs every project in [`playwright.config.mjs`](playwright.config.mjs) (see
"One Playwright install, many extensions" below) across 6 parallel workers by default, each
worker provisioning and tearing down its own isolated Cove instance.

`npm test` also builds what it installs: a `pretest` hook runs
[`scripts/publish-extensions.mjs`](../../scripts/publish-extensions.mjs), which publishes every
extension whose catalog entry declares an e2e suite. Do not add a manual publish step back - the one
non-obvious cost of not having one is that a first run is slow, because it also installs and builds
each extension's UI bundle.

## One Playwright install, many extensions

There is exactly **one** `node_modules`/`@playwright/test` install for the whole monorepo. This
harness lives at `tests/e2e/` and is published as the npm-workspace package `@cove-extensions/e2e`;
a root `npm install` hoists the single `@playwright/test` to the repo-root `node_modules` and
symlinks the harness there by name. Each extension's E2E suite runs as a Playwright **project** that
[`playwright.config.mjs`](playwright.config.mjs) derives from `extensions/catalog.json` - one per
entry declaring both `e2ePath` and `e2eProject`, with `testDir` at `<e2ePath>/tests` (e.g.
`extensions/Renamer/e2e/tests/`). The test _files_ live next to the extension they test, and each
imports the harness **by name** (`@cove-extensions/e2e`), never by a relative `../../../e2e/...`
path.

**This matters, not just a style preference:** two separate `@playwright/test` installs in the same
process break Playwright's internal module singleton (`Requiring @playwright/test second time`) the
moment one test file imports a fixture module from the other install. Because the extension's own
`e2e/package.json` depends on `@cove-extensions/e2e` (and never on `@playwright/test` directly),
workspace hoisting enforces the single install structurally - adding a new extension's suite means
declaring it in the catalog, not running `npm install`/`npx playwright install` inside the
extension's folder.

Run a single extension's suite with `--project`:

```sh
cd tests/e2e
npm test -- --project=renamer
```

Go through `npm test` rather than calling Playwright directly: the publish hook above is a `pretest`
script, so a direct `npx playwright test` skips it and stages whatever publish output happens to be
on disk. Staging refuses an assembly older than the extension's own project sources and names the
publish command in the failure, so a stale backend stops the run instead of being installed.

Each extension's own directory (e.g. `extensions/Renamer/e2e/`) has a minimal `package.json` that
declares `@cove-extensions/e2e` as a dependency and whose `test` script shells out to this pattern,
so `npm test` works the same whether you're standing in `tests/e2e/` or in the extension's own
folder. The root `package.json`'s `extensions/*/e2e` workspace glob auto-registers a new extension's
e2e workspace on the next root `npm install` - no root-config edit needed.

## Parallel execution

`fullyParallel: true` with `workers: process.env.CI ? 2 : 6` - tests run concurrently by default,
each against its own isolated Cove instance. This is safe because:

- Worker-shared-harness test files (the default - see `lib/fixtures.mjs`) each seed their own
  uniquely-named data per test (timestamp + random suffix), so concurrent tests never collide even
  when they land in the same worker.
- A worker's tests run one at a time. A test that changes an extension setting, disables the extension
  or restarts Cove stays on the shared harness and puts back what it changed when it ends. Renamer's
  `restoredOptions` fixture in `extensions/Renamer/e2e/lib/renamer-fixtures.mjs` does this for the
  stored settings.
- A test that uninstalls the extension, or that needs a state no test can put back, provisions a
  fresh, isolated instance **per test** through `isolatedHarnessFixtures` in `lib/fixtures.mjs`. That
  also points `baseUrl` and `api` at the instance, so the `page` fixture opens it.

**Worker count is capped, not left at Playwright's CPU-based default, and CI gets fewer workers
than local.** Each worker brings up its own Docker Compose stack and a real browser. Every stack a
worker starts joins that worker's network, so stacks do not draw on Docker's address pool; the cap is
what a machine's CPU and memory can carry. A GitHub-hosted runner has 4 vCPU and 16GB, and the peak is twice the worker
count because an isolated-harness spec can start a second stack alongside its worker's, so CI is
capped at 2. `retries: 2` is also CI-only, and a test that passes only on a retry still fails the run.
Override the worker count with `--workers=N`.

**If a run is killed or a worker crashes before `environment.up()` finishes**, Testcontainers' Ryuk
cleanup can leave containers running. Remove them with:

```sh
docker ps -a --filter "label=org.testcontainers=true" -q | xargs -r docker rm -f
docker ps -a --filter "name=testcontainers" -q | xargs -r docker rm -f
```

The first command covers the Whisparr, stub and download client containers, and the second the Compose
stacks. Both also stop any other run in progress on the same Docker daemon.

The networks are named `cove-e2e-<checkout hash>-<worker slot>` and are left in place on purpose. The
next run from the same checkout joins them.

## Writing your first test

[Add an end-to-end suite](https://alextomas955.github.io/cove-extensions/contributing/authoring-e2e) is
the add-a-suite guide, and the only one - it carries the folder to create and the two catalog fields
that register it. Start from [`tests/template.spec.mjs`](tests/template.spec.mjs);
`extensions/Renamer/e2e/` is the reference implementation. What follows here is harness reference:
what the fixtures give a test once the suite exists.

The `extension` fixture option is filled by `resolveExtensionPaths(import.meta.url, …)`, which
derives `repoRoot`/`publishDir`/`manifestPath` from the fixture file's own location - no
hand-rolled repo-root paths. The harness then assembles the package your extension's `catalog.json`
entry declares in its `artifacts` array and installs that, so a test runs against the same file set a
release ships.

```js
// from e.g. extensions/<YourExtension>/e2e/tests/your-test.spec.mjs
import { test, expect } from "@cove-extensions/e2e";
import { resolveExtensionPaths } from "@cove-extensions/e2e/resolve-extension";
import { visit } from "@cove-extensions/e2e/visit";

test.use({
  extension: resolveExtensionPaths(import.meta.url, {
    srcProject: "YourProject", // → src/YourProject/extension.json
  }),
});

test("your extension does the thing", async ({ api, page, baseUrl }) => {
  // api.get/post/put/delete talk straight to the running instance's REST API - no browser needed.
  const { json } = await api.get("/api/extensions");

  // page is a real Playwright page already navigated to the running instance's home page, past the
  // first-run wizard (see "Signing in" below) - use it for anything needing the real UI.
  const heading = page.getByRole("heading", { name: "Your Extension" });
  await visit(page, `${baseUrl}/settings/your-extension`, heading, "the settings page");
});
```

Open a page of the app with `visit()` from [`lib/visit.mjs`](lib/visit.mjs). It waits for an element that
only the loaded page draws. It loads the page again only when Cove itself failed to load it or the
machine's network changed during the load, so a page that stays blank fails the test.

### What the `extension` fixture option does

Setting `test.use({ extension: {...} })` at the top of a test file makes every test in that file
run against an instance with your extension already installed - see
[`lib/install-extension.mjs`](lib/install-extension.mjs), which uploads the package to the running
Cove through Cove's own install-from-ZIP route. Cove loads it without a restart, so a test of what
the extension does when the host starts calls `harness.restart()` first. If a test file has no
`extension` fixture set, it gets a clean instance with only Cove's built-in extensions installed.

The option is **worker-scoped**, and the install runs once per worker inside the `harness` fixture
rather than once per test. Two consequences: an override in an
extension's own fixtures file must declare `{ scope: "worker", option: true }` to match, and
Playwright reuses a worker only across files whose worker fixtures agree, so two extensions' files
never share one instance.

### Signing in

Cove's frontend hard-gates the **entire** app behind a first-run setup wizard until an owner
account exists - there is no button to dismiss it while `ownerMissing` is true (confirmed directly:
clicking "Skip setup for now" does nothing in that state). The `harness` fixture calls
`bootstrapOwner()` once per worker before any test runs, and the `page` fixture pre-seeds
`sessionStorage`'s `cove-setup-dismissed` flag via `addInitScript` so the wizard's _other_ gate
(`needsSetup`, which the host may raise for its own reasons on a fresh container) doesn't block every
UI test either. Authentication is off by default (see "Scope" below), so no login is needed. You
don't need to do anything for this - every `page` fixture use already lands on the real app. See `lib/harness.mjs`'s
`bootstrapOwner()` doc comment for the full mechanism if you need to touch this.

### Available fixtures

| Fixture   | What it gives you                                                                                                          |
| --------- | -------------------------------------------------------------------------------------------------------------------------- |
| `baseUrl` | The running instance's URL (e.g. `http://localhost:54321`) - a fresh random port every run                                 |
| `api`     | `{ get, post, put, delete }` helpers for calling the instance's REST API directly, no browser                              |
| `page`    | A real Playwright `Page`, already navigated to `baseUrl` and past the first-run wizard                                     |
| `harness` | The raw harness handle, if you need lower-level control (`container` for direct `exec`/file copy, `restart`, `stop`, etc.) |

One Cove instance is shared per Playwright **worker** (not per test) to keep the suite fast -
booting a fresh container per test would make even a small suite slow. This means your tests must
not depend on a clean database between tests within the same file; seed your own uniquely-named
test data per test instead of relying on an empty instance. If your test uninstalls the extension,
give it a dedicated instance through `isolatedHarnessFixtures` - see Renamer's `undo-restore.spec.mjs`
for the pattern.

## Running locally vs CI

Locally: `npm test` (runs every project, 6 parallel workers) or `npm test -- --project=<name>` for
one extension - see Quick start and "One Playwright install, many extensions" above.

CI: the `.github/workflows/ci.yml` `e2e` job runs `playwright test --project=<name>` for each
catalog entry that declares an `e2ePath`/`e2eProject`, against the publish output the `build` job
produced, which the harness assembles as above. It skips `npm test` because the `pretest` hook would
publish the extension again. It runs that command once per
Cove version the workflow's axis resolves, passing the image tag in `COVE_E2E_TAG` - so which Cove a
run boots is CI's choice, and locally it is the declared floor. An entry that declares `e2eShards`
gets one job per shard, each with its own `--shard`. One axis leg runs a `@smoke`
selection rather than the whole suite; `ci.yml` states which and why, and that file is the place
to read it rather than here. There is no CI-only fork of the harness itself; the same
`docker-compose.yml`, install helpers, and fixtures run in both places.

## When a test fails

Playwright prints which step failed (container boot / extension install / a specific assertion),
not just a generic timeout - the harness's readiness helpers raise a specific error naming what
didn't happen in time. Playwright also keeps a trace of every failed attempt
(`test-results/*/trace.zip`, openable with `npx playwright show-trace <path>`) and a screenshot. In CI,
a failed attempt keeps its trace even when its retry passes.

A test that uses `page` also fails when the page raises an uncaught error or an extension's component
crashes, even when every assertion passed. The message is "the page raised an uncaught error or an
extension crashed", and it holds the browser's own text.

A failing test also reports what the browser saw, which is the difference between a page that was
slow and one that never painted. Two annotations can appear:

- `[browser]` - uncaught exceptions, `console.error` output, and requests that failed outright
  (a 404 is a response, so it is not one of these). A blank page with no entry here had no script
  error and no failed fetch, which points at the app not having rendered yet rather than at a defect
  in what it renders.
- `[infrastructure]` - the host did not answer `/health`, so the failure is the container's rather
  than the page's. A test on its own isolated harness reports its own host, not the worker's.

If a container is left running after an interrupted test run, see "Parallel execution" above for
the cleanup command.

### A page that renders nothing, with `net::ERR_NETWORK_CHANGED` against the app's own assets

The browser runs on the host and loads the app over a published container port. Chromium aborts
every in-flight request when a host IP address appears, and those requests are the app's own script
and stylesheet chunks, so the page renders nothing on the correct URL, with no script error and no
failed navigation to point at. There is no Chromium flag that turns the notifier off
([chromium 974711](https://bugs.chromium.org/p/chromium/issues/detail?id=974711),
[docker/for-linux#914](https://github.com/docker/for-linux/issues/914)).

A run has two sources of new host addresses, and each has its own guard:

- **A new bridge network takes an IPv4 address.** `lib/global-setup.mjs` creates one network per
  worker slot before any browser starts, and every stack that worker starts joins it
  (`COVE_E2E_NETWORK` overrides the base name). Two stacks can share a network, so each stack's
  database and Cove answer to names of their own there, `db-<stack token>` and `cove-<stack token>`.
- **Attaching a container creates a veth, and the kernel runs IPv6 address configuration on it.** CI
  sets `net.ipv6.conf.default.disable_ipv6=1` before the suite. Locally, disable IPv6 on the host if
  you see this.

Neither happens on Docker Desktop for macOS, where the bridges live inside Docker's VM: creating a
network there changes none of the host's interfaces or addresses.

## How it works (implementation notes)

Each file under `lib/` states its own contract. These are the facts that span more than one of them.

- **The stack.** [`docker/docker-compose.yml`](docker/docker-compose.yml) starts the official
  `ghcr.io/yourcove/cove-app` image and a `pgvector/pgvector` Postgres container with ephemeral state,
  on a free host port that Docker assigns (`COVE_E2E_PORT` overrides it). `startHarness()` in
  [`lib/harness.mjs`](lib/harness.mjs) drives it through
  [Testcontainers](https://node.testcontainers.org/) and returns the handle the fixtures use.
- **The package.** [`lib/stage-extension.mjs`](lib/stage-extension.mjs) runs the same packer a release
  and a local dev deploy run, so a test installs the file set a release ships.
- **Media.** Cove has no endpoint that creates a library item without a file, so
  [`lib/seed-media.mjs`](lib/seed-media.mjs) copies a small real file into the container and registers
  it through Cove's own API.
- **Whisparr.** [`lib/whisparr-fixture.mjs`](lib/whisparr-fixture.mjs) starts a Whisparr v5 container
  on the network of a running harness Cove. Call the handle's `stop()` before `harness.stop()`. The
  image is declared in [`lib/whisparr-images.mjs`](lib/whisparr-images.mjs), pinned by digest because
  v5 publishes no release channel. Catalogue rows and import history are written straight into the
  app's own database by [`lib/whisparr-seed.mjs`](lib/whisparr-seed.mjs).
  The container cannot reach Whisparr's public services. Pass `metadataUrl` to give it a local
  metadata server, which an accepted add needs.
- **Waiting.** A read can lag behind the write that answered `200`. Poll it with `pollUntil()` from
  [`lib/poll.mjs`](lib/poll.mjs) rather than adding a fixed `sleep()`.

## Scope

This harness verifies extension install/lifecycle + behavior against a real Cove instance. It is the
only tier that exercises a shipped extension against a running host, so it covers what no unit tier
can see. For how it sits against the C# tiers, see
[`Renamer.Tests/README.md`](../../extensions/Renamer/src/Renamer.Tests/README.md).

**Authentication is off by default, and a spec file that needs it on says so.** The worker-shared
instances run `COVE__Auth__Enabled=false`, where every request resolves to a bypass
principal carrying wildcard permissions - so nothing about credentials or row-level authorization is
falsifiable there. `test.use({ coveEnv: { COVE_E2E_AUTH_ENABLED: "true" } })` at the top of a spec file
gives that file a worker and a Cove of its own with authentication on, and `harness`, `api`, `baseUrl`
and `page` all address it. `harness.createRestrictedUser()` then mints the non-owner principal Cove's
row-level filters actually apply to, which the owner's own token bypasses - pass its token to
`createApiClient` to drive a spec as that user while `api` stays the owner's. Renamer's
`authorization-filters.spec.mjs` is the worked example, including the assertion that keeps such a spec
from passing for the trivial reason that authentication was never on: the restricted principal must
not hold the wildcard permission the bypass principal carries.

It does not (yet):

- Support the GitHub-registry-backed install flow (the ZIP upload is the only install path).
- Run anywhere but on Linux containers. Cove ships no Windows container image, so the containerized
  suite is Linux-only and the Windows CI job builds and runs a unit tier instead. On a GitHub-hosted
  macOS runner the limit is permanent rather than pending, since those runners ship no Docker daemon at
  all - though no macOS job exists in this repo today.
