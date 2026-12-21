// The settings page against a live Cove and a running Whisparr.
//
// One test and its own Cove: the settings are instance-global, so a saved connection would reach any
// spec sharing the instance.
import { test as base, expect, createApiClient } from "@cove-extensions/e2e";
import { startWhisparr } from "@cove-extensions/e2e/whisparr";
import { SPEC_BUDGET_MS } from "../../lib/connected-fixture.mjs";
import {
  CALLBACK_STATUS_ROUTE,
  EXTENSION_ID,
  SETTINGS_PAGE_PATH,
  SETTINGS_ROUTE,
} from "../../lib/contract.mjs";
import { visit } from "../../lib/steps.mjs";
import { isolatedCoveFixture } from "../../lib/whisparr-sync-fixtures.mjs";

const STATUS_PATH = "/api/v5/system/status";

const NOTIFICATION_PATH = "/api/v5/notification";

// The build the fixture image is pinned to, written out so a moved image fails here.
const PINNED_VERSION = "5.0.0.320";

// The right shape for a key, and not the one the instance holds.
const WRONG_KEY = "0000000000000000000000000000dead";

const ANSWER_BUDGET_MS = 60_000;

const test = base.extend({
  isolatedHarness: isolatedCoveFixture(),

  whisparr: async ({ isolatedHarness }, use) => {
    const instance = await startWhisparr({
      network: isolatedHarness.container.getNetworkNames()[0],
    });
    try {
      await use(instance);
    } finally {
      await instance.stop();
    }
  },

  baseUrl: async ({ isolatedHarness }, use) => {
    await use(isolatedHarness.baseUrl);
  },
});

test.describe.configure({ timeout: SPEC_BUDGET_MS });

async function openPanel(page, baseUrl) {
  const addressField = page.getByLabel("Whisparr address", { exact: true });
  // Once a connection is stored and passes, its fields are in a closed row of the options card.
  const connectionRow = page.getByRole("button", { name: /^Connection/ });
  await visit(
    page,
    baseUrl,
    SETTINGS_PAGE_PATH,
    addressField.or(connectionRow).first(),
    "the connection panel",
  );
  if (!(await addressField.isVisible())) await connectionRow.click();

  return {
    addressField,
    connectionRow,
    keyField: page.getByLabel("API key", { exact: true }),
    callbackField: page.getByLabel("Address Whisparr can reach Cove at"),
    // The whole page is the connection form until an address and a key are stored.
    connectButton: page.getByRole("button", { name: /^Connect(?!ion)/ }),
    // The save bar is drawn only while something is unsaved or a save is being reported.
    saveButton: page.getByRole("button", { name: "Save changes" }),
    connectWebhookButton: page.getByRole("button", { name: "Connect Whisparr to Cove" }),
    webhookRow: page.getByRole("button", { name: /^Import webhook/ }),
    // The options card is the last card, so its last control is the page's.
    lastControl: page.getByRole("region", { name: "Options" }).getByRole("button").last(),
  };
}

test("the page reports a wrong key, stores a connection, connects Whisparr to Cove with one press, and keeps its last control clear of the save bar", async ({
  page,
  baseUrl,
  isolatedHarness,
  whisparr,
}) => {
  const owner = createApiClient(
    () => baseUrl,
    () => isolatedHarness.token,
  );
  const storedConnection = async () => {
    const read = await owner.get(SETTINGS_ROUTE);
    expect(read.status, `GET ${SETTINGS_ROUTE} answered: ${read.text.slice(0, 300)}`).toBe(200);
    return read.json.connection;
  };

  const status = await whisparr.api.get(STATUS_PATH);
  expect(status.json?.version, `${STATUS_PATH} answered ${status.status}`).toBe(PINNED_VERSION);

  const address = whisparr.internalBaseUrl;
  const panel = await openPanel(page, baseUrl);

  await test.step("a wrong key reads as a refused key, not as an unreachable address", async () => {
    await panel.addressField.fill(address);
    await panel.keyField.fill(WRONG_KEY);
    await panel.connectButton.click();

    await expect(page.getByText("Whisparr refused the API key.")).toBeVisible({
      timeout: ANSWER_BUDGET_MS,
    });
    await expect(page.getByText("Cove could not reach Whisparr at")).toHaveCount(0);
    expect((await storedConnection()).keyIsSet, "a refused key was stored").toBe(false);
  });

  await test.step("Connect stores the address and the key, then records the version", async () => {
    await panel.keyField.fill(whisparr.apiKey);
    await panel.connectButton.click();

    await expect(panel.connectButton).toHaveCount(0, { timeout: ANSWER_BUDGET_MS });
    await panel.connectionRow.click();
    await expect(page.getByText(`Connected to Whisparr ${PINNED_VERSION}`)).toBeVisible();
    // A saved key is never handed back.
    await expect(panel.keyField).toHaveValue("");
    await expect
      .poll(storedConnection, {
        message: "Connect did not store the connection with its version",
        timeout: ANSWER_BUDGET_MS,
      })
      .toMatchObject({ address, keyIsSet: true, recordedVersion: PINNED_VERSION });
  });

  await test.step("one press registers an address Whisparr reached, and it survives a reload", async () => {
    await panel.connectWebhookButton.click();

    // Read off the route: the status settles last, and leaving the page before it does cancels the
    // registration.
    let registered;
    await expect
      .poll(
        async () => {
          registered = (await owner.get(CALLBACK_STATUS_ROUTE)).json;
          return registered?.status;
        },
        {
          message: "Connect Whisparr to Cove did not register the webhook",
          timeout: ANSWER_BUDGET_MS,
        },
      )
      .toBe("registered");
    await expect(
      page.getByText(`Whisparr reaches Cove at ${registered.coveAddress}.`),
    ).toBeVisible();

    // The browser reaches this Cove at a published port on the host, which the Whisparr container
    // cannot reach, so the address registered has to be one Cove found for itself.
    expect(registered.coveAddress).not.toBe(baseUrl);
    const listed = await whisparr.api.get(NOTIFICATION_PATH);
    const urls = (listed.json ?? []).map(
      (entry) => entry.fields?.find((field) => field.name === "url")?.value,
    );
    expect(urls).toEqual([`${registered.coveAddress}/api/extensions/${EXTENSION_ID}/callback`]);

    const reloaded = await openPanel(page, baseUrl);
    await reloaded.webhookRow.click();
    await expect(reloaded.callbackField).toHaveValue(registered.coveAddress, {
      timeout: ANSWER_BUDGET_MS,
    });
  });

  await test.step("the page's last control is reachable at full scroll while the bar is shown", async () => {
    await panel.keyField.fill(whisparr.apiKey);
    await expect(panel.saveButton).toBeVisible();

    await panel.lastControl.evaluate((el) => {
      for (let node = el.parentElement; node !== null; node = node.parentElement) {
        node.scrollTop = node.scrollHeight;
      }
    });

    // Polled, because a page that scrolls smoothly is still moving when the scroll is asked for.
    await expect
      .poll(
        () =>
          panel.lastControl.evaluate((el) => {
            const box = el.getBoundingClientRect();
            const over = document.elementFromPoint(
              box.left + box.width / 2,
              box.top + box.height / 2,
            );
            return el.contains(over) ? "the control" : (over?.textContent ?? "");
          }),
        { message: "something else is drawn over the page's last control at full scroll" },
      )
      .toBe("the control");
  });
});
