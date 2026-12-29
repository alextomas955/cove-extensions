---
sidebar_position: 5
---

# Add an end-to-end suite

An end-to-end suite installs the packaged extension in a real Cove and drives it over HTTP and in a
browser. The shared harness in
[`tests/e2e/`](https://github.com/alextomas955/cove-extensions/tree/main/tests/e2e) does the setup. It is
the npm workspace package `@cove-extensions/e2e`.

Copy the shape of
[Research After Scan's suite](https://github.com/alextomas955/cove-extensions/tree/main/extensions/ResearchAfterScan/e2e),
which is small.
[Renamer's suite](https://github.com/alextomas955/cove-extensions/tree/main/extensions/Renamer/e2e) shows
browser tests.

## Before you start

- The extension's `catalog.json` entry must have an `artifacts` list. The harness installs exactly those
  files, and a missing one fails the run by name.
- Docker must be running.

## Step 1 - Create the `e2e/` folder

Create `extensions/<YourExt>/e2e/` with these files.

**`package.json`**. Depend on the harness by name, and never on `@playwright/test`. A second Playwright
install in one process breaks the run with `Requiring @playwright/test second time`.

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

**`lib/<yourext>-fixtures.mjs`**. This sets the `extension` option once for all your specs.
`extensionFromCatalog` takes the `name` of your `catalog.json` entry. It returns the extension's `id`, its
`route` in Cove, and the build output that the harness installs.

```js
import { test as baseTest, expect } from "@cove-extensions/e2e";
import { extensionFromCatalog } from "@cove-extensions/e2e/resolve-extension";

export const YOUREXT_EXTENSION = extensionFromCatalog("YourExt");

export const test = baseTest.extend({
  extension: [YOUREXT_EXTENSION, { scope: "worker", option: true }],
});

export { expect };
```

**`tests/*.spec.mjs`**. Import `test` and `expect` from your fixtures file:

```js
import { visit } from "@cove-extensions/e2e/visit";
import { test, expect } from "../lib/<yourext>-fixtures.mjs";

test("the settings page opens", { tag: "@smoke" }, async ({ api, page, baseUrl }) => {
  const { json } = await api.get("/api/extensions");
  expect(json.find((e) => e.id === "com.example.yourext")?.enabled).toBe(true);

  const heading = page.getByRole("heading", { name: "Your Extension" });
  await visit(page, `${baseUrl}/settings/your-extension`, heading, "the settings page");
});
```

**`lib/images.mjs`**, only if the suite starts containers of its own. Its default export is the list of
their images, which CI pulls before the run. Start a stand-in for an outside service with
`startNodeStub` from `@cove-extensions/e2e/stub-container`.

## Step 2 - Link the suite

Run `npm install` at the repo root. It links the harness so that its name resolves.

Nothing registers the suite. An extension in `catalog.json` that has an `e2e` folder gets a Playwright
project and a CI job. The project's name is the entry's `tagPrefix` without the slash. To run the suite, see
[Run the end-to-end suite](./testing#run-the-end-to-end-suite).

## What a test gets

| Fixture   | What it gives you                                                                                           |
| --------- | ----------------------------------------------------------------------------------------------------------- |
| `baseUrl` | The address of the running Cove. The port is different on every run.                                        |
| `api`     | `get`, `post`, `put` and `delete` for Cove's REST API, with no browser.                                     |
| `page`    | A Playwright `Page`, past the first-run wizard. The test opens an address itself.                           |
| `harness` | The running instance: `container` for commands and file copies, `restart()`, and the rest of its functions. |

- **The extension is installed once per worker.** Cove loads it without a restart. To test what the
  extension does when Cove starts, call `harness.restart()` first.
- **Open a page with `visit()`.** It waits for an element that only the loaded page draws. It loads the
  page again only when Cove or the network failed, so a page that stays blank still fails the test.
- **Authentication is off.** For a permission test, see
  [the harness README](https://github.com/alextomas955/cove-extensions/blob/main/tests/e2e/README.md#an-instance-with-authentication-on).

## Keep tests apart

All tests of a worker share one Cove, and tests run in parallel.

- Give the data that a test creates a unique name. Do not expect an empty library.
- Put back what a test changes, such as a setting. Renamer's `restoredOptions` fixture does this.
- If a test uninstalls the extension or cannot put something back, give it its own Cove with
  `isolatedHarnessFixtures`. Renamer's `undo-restore.spec.mjs` is the example. Each such test starts
  another container, so use it only when you must.

Tag one test per core behavior `@smoke`. On the newest stable Cove, CI runs only those, and a suite with
none fails there. See [What CI runs](./testing#what-ci-runs).
