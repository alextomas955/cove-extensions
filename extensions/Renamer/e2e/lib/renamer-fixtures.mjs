// This folder must not have its own @playwright/test, because Playwright refuses to run with two copies.
import { test as baseTest, expect } from "@cove-extensions/e2e";
import { resolveExtensionPaths } from "@cove-extensions/e2e/resolve-extension";

export const EXTENSION_ID = "com.alextomas955.renamer";
export const ROUTE = `/api/extensions/${EXTENSION_ID}`;

export const RENAMER_EXTENSION = resolveExtensionPaths(import.meta.url, {
  srcProject: "Renamer",
});

export const test = baseTest.extend({
  // The `harness` fixture reads this option once for each worker, so the override needs that scope too.
  extension: [RENAMER_EXTENSION, { scope: "worker", option: true }],

  // Later tests in the worker use the same Cove. Cove cannot delete an extension's value, and an empty document
  // loads as the defaults.
  restoredOptions: [
    async ({ api }, use) => {
      const route = `${ROUTE}/data`;
      const before = (await api.get(route)).json?.options ?? "{}";
      await use();
      const restore = await api.put(`${route}/options`, before);
      expect(restore.ok, `restoring the stored options answered ${restore.status}`).toBe(true);
    },
    { scope: "test" },
  ],
});

export { expect };

/** The stored options, with the PascalCase names of the C# record. */
export async function storedOptions(api) {
  const all = await api.get(`${ROUTE}/data`);
  expect(all.ok, `reading the extension store answered ${all.status}: ${all.text}`).toBe(true);
  const blob = all.json?.options;
  return blob ? JSON.parse(blob) : undefined;
}

export async function queryDb(harness, sql) {
  const result = await harness.execDb(
    ["sh", "-c", 'psql -v ON_ERROR_STOP=1 -tAX -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "$SQL"'],
    { env: { SQL: sql } },
  );
  expect(result.exitCode, `psql failed for [${sql}]: ${result.output}`).toBe(0);
  return result.output.trim();
}
export { seedVideo } from "@cove-extensions/e2e/seed-media";
export { pollUntil } from "@cove-extensions/e2e/poll";
