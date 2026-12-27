// The host enforces the permission this extension's routes declare, and gives no stored secret to a
// caller those permissions admit. Only a real host shows that: the route tests run the handlers without
// the host's middleware.
//
// Authentication is on. With it off the host gives every request a principal holding every
// permission, and no refusal below could fail. The tests share the one Cove that has it on.
import { test as base, expect, createApiClient } from "@cove-extensions/e2e";
import { startHarness } from "@cove-extensions/e2e/harness";
import { ACCESS_ROUTE, DATA_ROUTE, SETTINGS_ROUTE } from "../../lib/contract.mjs";
import { callbackSecret } from "../../lib/delivery-steps.mjs";
import { WHISPARR_SYNC_EXTENSION } from "../../lib/whisparr-sync-fixtures.mjs";

const SAVED_KEY = "e2ewriteonly7c41b9a6d2f80e35a1c4";
const SAVED_ADDRESS = "http://whisparr-not-started:6969";

// A member the stored options blob always carries, in the PascalCase spelling of its C# record.
const STORED_MEMBER = "UpgradeBehavior";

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

// Keeps the file on one worker, and so on one Cove.
test.describe.configure({ mode: "default" });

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
    expect((await anonymous.get(ACCESS_ROUTE)).status).toBe(401);

    const reader = await authHarness.createRestrictedUser({
      username: "e2e-read-tier",
      roleName: "e2e-read-tier",
      permissions: ["videos.read"],
    });
    const asReader = createApiClient(() => authHarness.baseUrl, reader.token);

    const admitted = await asReader.get(ACCESS_ROUTE);
    expect(admitted.status, admitted.text).toBe(200);

    // The handler refuses with the same status and code. Only the host names what is missing.
    const refused = await asReader.get(SETTINGS_ROUTE);
    expect(refused.status, refused.text).toBe(403);
    expect(refused.json).toEqual({ code: "FORBIDDEN", missing: ["extensions.configure"] });
  },
);

// Cove's bulk data route returns an extension's stored values whole to any caller its permission filter
// admits, so a secret withheld by the settings route and left in the store would still be readable. The
// address and the key live in a table this extension owns, so reading them back also shows that the host
// applied the extension's migrations.
test(
  "a saved key reaches neither the settings response nor the host's bulk data route, and the callback secret does not reach that route",
  { tag: "@smoke" },
  async ({ authHarness }) => {
    const owner = createApiClient(
      () => authHarness.baseUrl,
      () => authHarness.token,
    );
    const saved = await owner.put(SETTINGS_ROUTE, {
      connection: { address: SAVED_ADDRESS, keyWrite: "replace", apiKey: SAVED_KEY },
    });
    expect(saved.status, `PUT ${SETTINGS_ROUTE} answered: ${saved.text}`).toBe(200);
    expect(saved.text).not.toContain(SAVED_KEY);

    const read = await owner.get(SETTINGS_ROUTE);
    expect(read.status, `GET ${SETTINGS_ROUTE} answered: ${read.text}`).toBe(200);
    expect(read.json?.connection?.address).toBe(SAVED_ADDRESS);
    expect(read.json?.connection?.keyIsSet).toBe(true);
    expect(read.text).not.toContain(SAVED_KEY);

    const secret = await callbackSecret(owner);
    const bulk = await owner.get(DATA_ROUTE);
    expect(bulk.status, `GET ${DATA_ROUTE} answered: ${bulk.text}`).toBe(200);
    expect(bulk.text, "the bulk data route returned nothing of this extension").toContain(
      STORED_MEMBER,
    );
    expect(bulk.text).not.toContain(SAVED_KEY);
    expect(bulk.text).not.toContain(SAVED_ADDRESS);
    expect(bulk.text).not.toContain(secret);
  },
);
