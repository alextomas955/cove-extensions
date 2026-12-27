---
sidebar_position: 5
---

# Add an end-to-end suite

The shared end-to-end harness lives at [`tests/e2e/`](https://github.com/alextomas955/cove-extensions/tree/main/tests/e2e) and is published as the
npm-workspace package `@cove-extensions/e2e`. Every extension's suite imports it **by name**, never by
a relative path. Adding a suite is two steps.

For a small real suite, read
[`extensions/ResearchAfterScan/e2e/`](https://github.com/alextomas955/cove-extensions/tree/main/extensions/ResearchAfterScan/e2e).
For a full one, read
[`extensions/Renamer/e2e/`](https://github.com/alextomas955/cove-extensions/tree/main/extensions/Renamer/e2e).

## Prerequisites

- Your extension builds to a publish output (`artifacts/publish/` with the built DLL +
  `extension.json`) and, if it has a frontend, a UI bundle at `src/<UiProject>/dist/index.mjs`. This
  is produced for you by the `pretest` hook described under **Run it**.
- Your `catalog.json` entry declares an `artifacts` array. The harness installs the package that
  array declares - not the publish directory - so a file missing from it fails the run by name.
- Docker running (the harness boots a real Cove + Postgres instance per worker).

## Step 1 - Create the extension's `e2e/` folder

Under your extension, create `extensions/<YourExt>/e2e/` with:

**`package.json`** - depends on the harness by name; **never** its own `@playwright/test` (a second
Playwright install breaks Playwright's module singleton - the single hoisted install is enforced by
this dependency shape):

```json
{
  "name": "@cove-extensions/<yourext>-e2e",
  "private": true,
  "type": "module",
  "version": "0.1.0",
  "scripts": {
    "test": "cd ../../../tests/e2e && npm test -- --project=<yourext>"
  },
  "dependencies": {
    "@cove-extensions/e2e": "*"
  }
}
```

**`lib/<yourext>-fixtures.mjs`** - the thin wiring that pre-fills the `extension` fixture option so
individual specs don't repeat build paths. `resolveExtensionPaths` derives the paths from this
file's own location, so nothing hardcodes a distance to the repo root:

```js
import { test as baseTest, expect } from "@cove-extensions/e2e";
import { resolveExtensionPaths } from "@cove-extensions/e2e/resolve-extension";
// import any other helpers you need: '@cove-extensions/e2e/seed-media', '@cove-extensions/e2e/cove-api'

export const YOUREXT_EXTENSION = resolveExtensionPaths(import.meta.url, {
  srcProject: "YourProject", // → src/YourProject/extension.json
});

export const test = baseTest.extend({
  extension: [YOUREXT_EXTENSION, { scope: "worker", option: true }],
});

export { expect };
```

**`tests/<name>.spec.mjs`** - your tests. Import `test` from your own fixtures module, so your extension
is installed before the first test runs:

```js
import { visit } from "@cove-extensions/e2e/visit";
import { test, expect } from "../lib/<yourext>-fixtures.mjs";

test("the settings page opens", { tag: "@smoke" }, async ({ api, page, baseUrl }) => {
  // `api` calls the running Cove directly, with no browser.
  const { json } = await api.get("/api/extensions");
  expect(json.find((e) => e.id === "com.example.yourext")?.enabled).toBe(true);

  // `page` is already past Cove's first-run setup.
  const heading = page.getByRole("heading", { name: "Your Extension" });
  await visit(page, `${baseUrl}/settings/your-extension`, heading, "the settings page");
});
```

**`lib/images.mjs`** - only if the suite starts containers of its own. Its default export is the list of
their images, which CI pulls before the suite runs. Start a stand-in for an outside service with
`startNodeStub` from `@cove-extensions/e2e/stub-container`.

## Step 2 - Register the suite in the catalog

Add `e2ePath` and `e2eProject` to your extension's entry in
[`extensions/catalog.json`](https://github.com/alextomas955/cove-extensions/blob/main/extensions/catalog.json):

```json
"e2ePath": "extensions/YourExt/e2e",
"e2eProject": "<yourext>"
```

Those two fields are the whole registration.
[`tests/e2e/playwright.config.mjs`](https://github.com/alextomas955/cove-extensions/blob/main/tests/e2e/playwright.config.mjs)
derives its `projects` from the catalog - one project per entry declaring both fields, named
`e2eProject` with `testDir` at `<e2ePath>/tests` - so there is no Playwright config to edit, and CI
reads the same two fields to decide which `--project` to run. An entry declaring only one of them
gets no project at all.

Then run `npm install` **at the repo root** once. The root `package.json`'s `extensions/*/e2e`
workspace glob picks up the new `e2e` folder automatically - no root-config edit is needed, and the
harness is symlinked into `node_modules` so `@cove-extensions/e2e` resolves by name.

## Run it

```sh
cd tests/e2e
npm test -- --project=<yourext>
```

`npm test` builds what it installs: a `pretest` hook runs
[`scripts/publish-extensions.mjs`](https://github.com/alextomas955/cove-extensions/blob/main/scripts/publish-extensions.mjs),
which publishes every extension whose catalog entry declares an e2e suite. Running `npx playwright
test` directly skips that hook, so the suite installs whatever publish output is already on disk.

CI's `e2e` job in `.github/workflows/ci.yml` runs the same harness for every catalog entry that declares
`e2ePath` and `e2eProject`. It installs the output of the build job, so it runs Playwright directly.

- A pull request and a push to `main` run the whole suite against the `minCoveVersion` that the
  extension declares.
- The daily run and a release tag also test newer Cove releases, if there are any. On the newest stable
  release they run only the tests tagged `@smoke`. On the newest pre-release they run the whole suite,
  and a failure there does not block.

Tag one test per core behavior `@smoke`. A suite with no `@smoke` test fails on the newest stable
release, because Playwright finds no test to run.

See [`tests/e2e/README.md`](https://github.com/alextomas955/cove-extensions/blob/main/tests/e2e/README.md) for the full harness reference (fixtures,
parallel execution, cleanup, implementation notes).
