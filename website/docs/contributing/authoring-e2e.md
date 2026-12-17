---
sidebar_position: 5
---

# Adding an Extension's E2E Suite

The shared end-to-end harness lives at [`tests/e2e/`](https://github.com/alextomas955/cove-extensions/tree/main/tests/e2e) and is published as the
npm-workspace package `@cove-extensions/e2e`. Every extension's own E2E suite imports it **by
name**, so there is no `../../../e2e/...` relative-path archaeology and no hand-rolled repo-root
math. Adding a new extension's suite is two steps.

Renamer is the reference implementation - copy its shape from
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
// import any other helpers you need: '@cove-extensions/e2e/seed-media', '@cove-extensions/e2e/poll'

export const YOUREXT_EXTENSION = resolveExtensionPaths(import.meta.url, {
  srcProject: "YourProject", // → src/YourProject/extension.json
});

export const test = baseTest.extend({
  extension: [YOUREXT_EXTENSION, { scope: "worker", option: true }],
});

export { expect };
```

**`tests/*.spec.mjs`** - your actual tests. Start from
[`tests/e2e/tests/template.spec.mjs`](https://github.com/alextomas955/cove-extensions/blob/main/tests/e2e/tests/template.spec.mjs) (change its imports from
`../lib/...` to `@cove-extensions/e2e` when you copy it out of the harness), or import your own
`../lib/<yourext>-fixtures.mjs` for the pre-wired `test`.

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

CI runs the same harness against every catalog entry that declares `e2ePath`/`e2eProject` - see
`.github/workflows/ci.yml`'s `e2e` job. There is no CI-only fork of the harness. CI installs the build
job's output instead of letting the `pretest` hook publish again, so it runs Playwright directly. The command is not
byte-identical across legs, though: that job is a matrix over Cove images, and the leg pinned to the
newest released host runs only the `@smoke`-tagged subset, while the other leg runs the suite
unfiltered. So a spec left untagged is exercised on one leg, not both.

See [`tests/e2e/README.md`](https://github.com/alextomas955/cove-extensions/blob/main/tests/e2e/README.md) for the full harness reference (fixtures,
parallel execution, cleanup, implementation notes).
