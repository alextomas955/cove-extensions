// The host enforces the permission this extension's routes declare. Only a real host shows that:
// the route tests run the handlers without the host's middleware.
//
// Authentication is on. With it off the host gives every request a principal holding every
// permission, and no refusal below could fail.
import { test as base, expect, createApiClient } from "@cove-extensions/e2e";
import { startHarness } from "@cove-extensions/e2e/harness";
import { HOST_CONFIGURATION_ROUTE, SETTINGS_ROUTE } from "../../lib/contract.mjs";
import { WHISPARR_SYNC_EXTENSION } from "../../lib/whisparr-sync-fixtures.mjs";

const test = base.extend({
  authHarness: [
    async ({}, use) => {
      const authHarness = await startHarness({ env: { COVE_E2E_AUTH_ENABLED: "true" } });
      try {
        await authHarness.bootstrapOwner();
        await authHarness.installExtension(WHISPARR_SYNC_EXTENSION);
        await use(authHarness);
      } finally {
        await authHarness.stop();
      }
    },
    { scope: "worker" },
  ],
});

// `@smoke` marks one test per host contract this extension rests on: the host enforces the declared
// permissions, builds the tables the extension owns, runs its worker and cancels it, mounts its
// bundle, never serves a stored secret on its bulk data route, and takes a delivery through the
// callback into the library. `ci.yml` selects them with `--grep @smoke` on the newest-GA leg, where
// the subject is the host. A test whose answer comes from Whisparr does not belong in the selection.
test(
  "the host admits a caller to the read tier and refuses it the configure tier",
  { tag: "@smoke" },
  async ({ authHarness }) => {
    const anonymous = createApiClient(() => authHarness.baseUrl);
    expect((await anonymous.get(HOST_CONFIGURATION_ROUTE)).status).toBe(401);

    const reader = await authHarness.createRestrictedUser({
      username: "e2e-read-tier",
      roleName: "e2e-read-tier",
      permissions: ["videos.read"],
    });
    const asReader = createApiClient(() => authHarness.baseUrl, reader.token);

    const admitted = await asReader.get(HOST_CONFIGURATION_ROUTE);
    expect(admitted.status, admitted.text).toBe(200);

    // The handler refuses with the same status and code. Only the host names what is missing.
    const refused = await asReader.get(SETTINGS_ROUTE);
    expect(refused.status, refused.text).toBe(403);
    expect(refused.json).toEqual({ code: "FORBIDDEN", missing: ["extensions.configure"] });
  },
);
