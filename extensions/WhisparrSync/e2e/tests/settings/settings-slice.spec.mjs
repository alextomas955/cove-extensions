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
  await visit(page, baseUrl, SETTINGS_PAGE_PATH, addressField, "the connection panel");

  return {
    addressField,
    keyField: page.getByLabel("API key", { exact: true }),
    callbackField: page.getByLabel("Callback address"),
    testButton: page.getByRole("button", { name: "Test connection" }),
    // The save bar is drawn only while something is unsaved or a save is being reported.
    saveButton: page.getByRole("button", { name: "Save changes" }),
    registerButton: page.getByRole("button", { name: "Register in Whisparr" }),
    // Its name carries the reason while it is unavailable.
    syncButton: page.getByRole("button", { name: /^Sync library to Whisparr/ }),
  };
}

test("the page reports a wrong key, stores a connection and a callback address, and keeps its last control clear of the save bar", async ({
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
    await panel.testButton.click();

    await expect(page.getByText("Whisparr turned that API key down.")).toBeVisible({
      timeout: ANSWER_BUDGET_MS,
    });
    await expect(page.getByText("Nothing answered at")).toHaveCount(0);
  });

  await test.step("connecting stores the address and the key", async () => {
    await panel.keyField.fill(whisparr.apiKey);
    await panel.testButton.click();
    await expect(page.getByText(`Connected to Whisparr ${PINNED_VERSION}`)).toBeVisible({
      timeout: ANSWER_BUDGET_MS,
    });

    await panel.saveButton.click();
    await expect(page.getByText("Settings saved.", { exact: true })).toBeVisible({
      timeout: ANSWER_BUDGET_MS,
    });
    expect(await storedConnection()).toMatchObject({ address, keyIsSet: true });
  });

  await test.step("testing the stored connection records the version", async () => {
    // A saved key is never handed back, and a test with the field blank asks about the stored one.
    await expect(panel.keyField).toHaveValue("");
    await panel.testButton.click();

    await expect(page.getByText(`Whisparr reported ${PINNED_VERSION} · verified`)).toBeVisible({
      timeout: ANSWER_BUDGET_MS,
    });
    await expect(page.getByText("Whisparr last reachable")).toBeVisible();
    expect((await storedConnection()).recordedVersion).toBe(PINNED_VERSION);
  });

  await test.step("a callback address edit survives a reload", async () => {
    const edited = `${isolatedHarness.internalBaseUrl}/api/extensions/${EXTENSION_ID}/callback`;
    await expect(panel.callbackField).toHaveValue(/\/callback$/);
    await panel.callbackField.fill(edited);
    await panel.registerButton.click();

    // Read off the route: the field shows the typed text whatever was stored.
    await expect
      .poll(async () => (await owner.get(CALLBACK_STATUS_ROUTE)).json?.registeredAddress, {
        message: "the registration did not store the edited callback address",
        timeout: ANSWER_BUDGET_MS,
      })
      .toBe(edited);

    const reloaded = await openPanel(page, baseUrl);
    await expect(reloaded.callbackField).toHaveValue(edited, { timeout: ANSWER_BUDGET_MS });
  });

  await test.step("the page's last control is reachable at full scroll while the bar is shown", async () => {
    await panel.keyField.fill(whisparr.apiKey);
    await expect(panel.saveButton).toBeVisible();

    await panel.syncButton.evaluate((el) => {
      for (let node = el.parentElement; node !== null; node = node.parentElement) {
        node.scrollTop = node.scrollHeight;
      }
    });

    // Polled, because a page that scrolls smoothly is still moving when the scroll is asked for.
    await expect
      .poll(
        () =>
          panel.syncButton.evaluate((el) => {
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
