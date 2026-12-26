// Registering the import callback against a live Whisparr. What a registration did is read off
// Whisparr's own list, because Whisparr can accept an update and leave the notification at the old
// address.
import { expect } from "@cove-extensions/e2e";

import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import {
  CALLBACK_REGISTER_ROUTE,
  CALLBACK_STATUS_ROUTE,
  EXTENSION_ID,
} from "../../lib/contract.mjs";

const NOTIFICATION_PATH = "/api/v5/notification";

const REGISTRATION_NAME = "Cove Whisparr Sync";

const COVE_PORT = 5073;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// A ready setup includes the registration this spec makes.
test.use({ setupReady: false });

/** Every notification the instance holds under this product's name, read through its own API. */
async function registrationsOn(whisparr) {
  const listed = await whisparr.api.get(NOTIFICATION_PATH);
  expect(
    listed.status,
    `the instance did not answer ${NOTIFICATION_PATH}: ${listed.text.slice(0, 300)}`,
  ).toBe(200);
  return (listed.json ?? []).filter((entry) => entry.name === REGISTRATION_NAME);
}

/** The address one listed notification posts to, read out of its own fields array. */
const addressOf = (entry) => entry.fields?.find((field) => field.name === "url")?.value ?? null;

/**
 * Cove's own address by number. Whisparr tests a webhook when it saves one and refuses an address that
 * does not resolve, so a move needs a second address that reaches this same Cove.
 */
async function secondCoveHost(isolatedCove) {
  const { output } = await isolatedCove.exec(["sh", "-c", "hostname -i"]);
  const [address] = output.trim().split(/\s+/).filter(Boolean);
  expect(address, `the Cove container reported no in-network address: ${output}`).toMatch(
    /^\d+\.\d+\.\d+\.\d+$/,
  );
  return `http://${address}:${COVE_PORT}`;
}

test("registering twice leaves one notification, moved to the second address", async ({
  connected,
  isolatedCove,
}) => {
  const { api, whisparr } = connected;
  const firstHost = isolatedCove.internalBaseUrl;
  const secondHost = await secondCoveHost(isolatedCove);

  expect(
    await registrationsOn(whisparr),
    `the instance already held a notification named "${REGISTRATION_NAME}" before anything registered one`,
  ).toHaveLength(0);

  const before = await api.get(CALLBACK_STATUS_ROUTE);
  expect(before.status, before.text.slice(0, 300)).toBe(200);
  expect(before.json.status).toBe("notCheckedYet");

  // Asserted only here: once an address is registered, a delivery can arrive at any point.
  expect(before.json.lastEventSecretPosition ?? null).toBeNull();

  const first = await api.post(CALLBACK_REGISTER_ROUTE, {
    callbackAddress: `${firstHost}/api/extensions/${EXTENSION_ID}/callback`,
  });

  expect(
    { status: first.status, refusal: first.json?.refusal ?? null },
    first.text.slice(0, 300),
  ).toEqual({ status: 200, refusal: null });

  const afterFirst = await registrationsOn(whisparr);
  expect(
    afterFirst,
    `the instance does not hold exactly one notification named "${REGISTRATION_NAME}" after the first registration`,
  ).toHaveLength(1);
  expect(addressOf(afterFirst[0])).toBe(`${firstHost}/api/extensions/${EXTENSION_ID}/callback`);

  // The secret travels in a header, never in the address.
  expect(addressOf(afterFirst[0])).not.toContain("?");
  expect(first.json.registeredAddress).not.toContain("?");

  const second = await api.post(CALLBACK_REGISTER_ROUTE, {
    callbackAddress: `${secondHost}/api/extensions/${EXTENSION_ID}/callback`,
  });
  expect(
    { status: second.status, refusal: second.json?.refusal ?? null },
    second.text.slice(0, 300),
  ).toEqual({ status: 200, refusal: null });

  const afterSecond = await registrationsOn(whisparr);
  expect(
    afterSecond,
    `registering twice left ${afterSecond.length} notifications named "${REGISTRATION_NAME}"`,
  ).toHaveLength(1);
  expect(
    addressOf(afterSecond[0]),
    "the second registration was accepted and the notification still points at the first address",
  ).toBe(`${secondHost}/api/extensions/${EXTENSION_ID}/callback`);
  expect(
    afterSecond[0].id,
    "the second registration replaced the entry rather than updating it in place",
  ).toBe(afterFirst[0].id);

  const after = await api.get(CALLBACK_STATUS_ROUTE);
  expect(after.status, after.text.slice(0, 300)).toBe(200);
  expect(after.json.status).toBe("registered");
  expect(after.json.registeredAddress).toBe(
    `${secondHost}/api/extensions/${EXTENSION_ID}/callback`,
  );
});
