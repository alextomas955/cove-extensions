---
sidebar_position: 5
---

# Add an end-to-end suite

An end-to-end suite installs the packaged extension in a real Cove and drives it over HTTP and in a
browser. The shared harness in
[`tests/e2e/`](https://github.com/alextomas955/cove-extensions/tree/main/tests/e2e) does the setup. It is
the npm workspace package `@cove-extensions/e2e`.

Copy the shape of
[Renamer's suite](https://github.com/alextomas955/cove-extensions/tree/main/extensions/Renamer/e2e).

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
`resolveExtensionPaths` finds the build output from the location of this file.

```js
import { test as baseTest, expect } from "@cove-extensions/e2e";
import { resolveExtensionPaths } from "@cove-extensions/e2e/resolve-extension";

export const YOUREXT_EXTENSION = resolveExtensionPaths(import.meta.url, {
  srcProject: "YourProject", // → src/YourProject/extension.json
});

export const test = baseTest.extend({
  extension: [YOUREXT_EXTENSION, { scope: "worker", option: true }],
});

export { expect };
```

**`tests/*.spec.mjs`**. Import `test` and `expect` from your fixtures file:

```js
import { visit } from "@cove-extensions/e2e/visit";
import { test, expect } from "../lib/<yourext>-fixtures.mjs";

test("the settings page opens", async ({ api, page, baseUrl }) => {
  const { ok } = await api.get("/api/extensions");
  expect(ok).toBe(true);

  const heading = page.getByRole("heading", { name: "Your Extension" });
  await visit(page, `${baseUrl}/settings/your-extension`, heading, "the settings page");
});
```

[`template.spec.mjs`](https://github.com/alextomas955/cove-extensions/blob/main/tests/e2e/tests/template.spec.mjs)
is a file you can copy instead.

## Step 2 - Register the suite

1. Add both fields to the extension's entry in
   [`extensions/catalog.json`](https://github.com/alextomas955/cove-extensions/blob/main/extensions/catalog.json).
   An entry with only one of them gets no suite.

   ```json
   "e2ePath": "extensions/YourExt/e2e",
   "e2eProject": "<yourext>"
   ```

2. Run `npm install` at the repo root. It links the harness so that its name resolves.

The Playwright config and CI read the catalog, so neither needs an edit. To run the suite, see
[Run the end-to-end suite](./testing#run-the-end-to-end-suite).

## What a test gets

| Fixture   | What it gives you                                                                                           |
| --------- | ----------------------------------------------------------------------------------------------------------- |
| `baseUrl` | The address of the running Cove. The port is different on every run.                                        |
| `api`     | `get`, `post`, `put` and `delete` for Cove's REST API, with no browser.                                     |
| `page`    | A Playwright `Page`, already open on Cove's home page and past the first-run wizard.                        |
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
