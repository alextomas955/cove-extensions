// The stored secrets are write-only against the running host. Cove's bulk data route returns an
// extension's stored values whole to any caller its permission filter admits, so a secret withheld by
// the settings route and left in the store would still be readable.
//
// The address and the key live in a table this extension owns, so reading them back also shows that
// the host applied the extension's migrations.
import { test as base, expect, createApiClient } from "@cove-extensions/e2e";
import { DATA_ROUTE, SETTINGS_ROUTE } from "../../lib/contract.mjs";
import { callbackSecret } from "../../lib/steps.mjs";
import { isolatedCoveFixture } from "../../lib/whisparr-sync-fixtures.mjs";

const SAVED_KEY = "e2ewriteonly7c41b9a6d2f80e35a1c4";
const SAVED_ADDRESS = "http://whisparr-not-started:6969";

// A member the stored options blob always carries, in the PascalCase spelling of its C# record.
const STORED_MEMBER = "UpgradeBehavior";

const test = base.extend({
  isolatedHarness: isolatedCoveFixture(),
});

// `@smoke` - part of the selection host-configuration.spec.mjs explains.
test(
  "a saved key reaches neither the settings response nor the host's bulk data route, and the callback secret does not reach that route",
  { tag: "@smoke" },
  async ({ isolatedHarness }) => {
    const owner = createApiClient(
      () => isolatedHarness.baseUrl,
      () => isolatedHarness.token,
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
