// The API key is write-only against the RUNNING host, not only in the design.
//
// Two routes are read, and the second is the one that matters. The extension's own settings response
// is the surface this extension controls; Cove's bulk `GET /api/extensions/{id}/data` returns an
// extension's stored values whole, to any caller its permission filter admits. A key kept out of the first and left in the second would still be readable, so both are
// asserted here.
//
// Each read is paired with a control that the answer described this extension at all: a route that
// returned nothing would satisfy a "does not contain the key" assertion exactly as a route that
// correctly withholds it does.
//
// Its own instance: this writes settings, which are instance-global.
import { test as base, expect, createApiClient } from "@cove-extensions/e2e";
import { DATA_ROUTE, SETTINGS_ROUTE } from "../../lib/contract.mjs";
import { isolatedCoveFixture } from "../../lib/whisparr-sync-fixtures.mjs";

// Synthetic and authorises nothing: no instance is reached in this spec. Distinctive enough that a
// substring search for it cannot match anything else the responses carry.
const SAVED_KEY = "e2ewriteonly7c41b9a6d2f80e35a1c4";
const SAVED_ADDRESS = "http://whisparr-not-started:6969";

// A member the stored options blob always carries, transcribed from the C# record's PascalCase name.
const STORED_MEMBER = "UpgradeBehavior";

const test = base.extend({
  isolatedHarness: isolatedCoveFixture(),
});

// `@smoke` - part of the selection host-configuration.spec.mjs explains.
test(
  "a saved key reaches neither the settings response nor the host's bulk data route",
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
    expect(saved.json?.connection?.keyIsSet, "the save did not store the key at all").toBe(true);
    expect(saved.text).not.toContain(SAVED_KEY);

    const read = await owner.get(SETTINGS_ROUTE);

    expect(read.status, `GET ${SETTINGS_ROUTE} answered: ${read.text}`).toBe(200);
    expect(read.json?.connection?.address).toBe(SAVED_ADDRESS);
    expect(read.json?.connection?.keyIsSet).toBe(true);
    expect(read.text).not.toContain(SAVED_KEY);

    const bulk = await owner.get(DATA_ROUTE);

    expect(bulk.status, `GET ${DATA_ROUTE} answered: ${bulk.text}`).toBe(200);
    // The discriminating control: the bulk route DID return this extension's stored values, so its
    // silence about the key is about the key rather than about an empty answer. Matched on a member
    // name rather than a quoted one: the blob arrives as a JSON string inside the answer, so every
    // quote in it is escaped.
    expect(
      bulk.text,
      "the bulk data route returned nothing of this extension, so it is no evidence about the key",
    ).toContain(STORED_MEMBER);
    expect(bulk.text).not.toContain(SAVED_KEY);
    // The address is held in the credential row with the key, and the row is not served here.
    expect(bulk.text).not.toContain(SAVED_ADDRESS);
  },
);

test("a save carrying a blank key keeps the stored one", async ({ isolatedHarness }) => {
  const owner = createApiClient(
    () => isolatedHarness.baseUrl,
    () => isolatedHarness.token,
  );

  const stored = await owner.put(SETTINGS_ROUTE, {
    connection: { address: SAVED_ADDRESS, keyWrite: "replace", apiKey: SAVED_KEY },
  });
  expect(stored.json?.connection?.keyIsSet).toBe(true);

  // The page cannot resubmit a key it was never given back, so this is what every later save looks
  // like unless the operator types a new one.
  const resaved = await owner.put(SETTINGS_ROUTE, {
    connection: { address: `${SAVED_ADDRESS}/`, keyWrite: "replace", apiKey: "" },
  });

  expect(resaved.status, `PUT ${SETTINGS_ROUTE} answered: ${resaved.text}`).toBe(200);
  expect(resaved.json?.connection?.keyIsSet, "a blank key removed the stored one").toBe(true);

  const cleared = await owner.put(SETTINGS_ROUTE, {
    connection: { address: SAVED_ADDRESS, keyWrite: "clear", apiKey: null },
  });

  expect(cleared.status, `PUT ${SETTINGS_ROUTE} answered: ${cleared.text}`).toBe(200);
  expect(cleared.json?.connection?.keyIsSet, "an explicit clear left the key in place").toBe(false);
});
