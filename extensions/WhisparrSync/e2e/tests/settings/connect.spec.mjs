import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import { SPEC_BUDGET_MS, test as base } from "../../lib/connected-fixture.mjs";
import {
  CALLBACK_STATUS_ROUTE,
  EXTENSION_ID,
  SETTINGS_PAGE_PATH,
  SETTINGS_ROUTE,
} from "../../lib/contract.mjs";
import { startWhisparr } from "../../lib/whisparr-fixture.mjs";

const STATUS_PATH = "/api/v5/system/status";

const NOTIFICATION_PATH = "/api/v5/notification";

// The build the fixture image is pinned to, so a moved image fails here.
const PINNED_VERSION = "5.0.0.486";

const WRONG_KEY = "0000000000000000000000000000dead";

const ANSWER_BUDGET_MS = 60_000;

const test = base.extend({
  whisparr: async ({ isolatedCove }, use) => {
    const instance = await startWhisparr({
      network: isolatedCove.container.getNetworkNames()[0],
    });
    try {
      await use(instance);
    } finally {
      await instance.stop();
    }
  },
});

test.describe.configure({ timeout: SPEC_BUDGET_MS });

async function openPanel(page, baseUrl) {
  const addressField = page.getByLabel("Whisparr address", { exact: true });
  // Once a connection is stored and passes, its fields are in a closed row of the connection card.
  const connectionRow = page.getByRole("button", {
    name: "Change Whisparr address and API key",
    exact: true,
  });
  await visit(
    page,
    `${baseUrl}${SETTINGS_PAGE_PATH}`,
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
    webhookRow: page.getByRole("button", { name: "Change Import webhook", exact: true }),
    // The sync card is the last card, so its last control is the page's.
    lastControl: page.getByRole("region", { name: "Library sync" }).getByRole("button").last(),
  };
}

test("the page reports a wrong key, and one Connect stores the connection and connects Whisparr to Cove, and the last control stays clear of the save bar", async ({
  page,
  baseUrl,
  api,
  whisparr,
}) => {
  const storedConnection = async () => {
    const read = await api.get(SETTINGS_ROUTE);
    expect(read.status, `GET ${SETTINGS_ROUTE} answered: ${read.text.slice(0, 300)}`).toBe(200);
    return read.json.connection;
  };

  const status = await whisparr.api.get(STATUS_PATH);
  expect(status.json?.version, `${STATUS_PATH} answered ${status.status}`).toBe(PINNED_VERSION);

  const address = whisparr.internalBaseUrl;
  // The alias of the Whisparr container, which only the containers beside it resolve.
  const cannotOpen = page.getByText(`Your browser probably cannot open ${address}`);
  const webAddress = page.getByLabel("Whisparr web address", { exact: true });
  const panel = await openPanel(page, baseUrl);

  await test.step("a wrong key reads as a refused key, not as an unreachable address", async () => {
    await panel.addressField.fill(address);
    await panel.keyField.fill(WRONG_KEY);
    await expect(cannotOpen, "no web address was asked for").toContainText(
      "Enter the address you use to open Whisparr in your browser",
    );
    await panel.connectButton.click();

    await expect(page.getByText("Whisparr refused the API key.")).toBeVisible({
      timeout: ANSWER_BUDGET_MS,
    });
    await expect(page.getByText("Whisparr did not answer at")).toHaveCount(0);
    expect((await storedConnection()).keyIsSet, "a refused key was stored").toBe(false);
  });

  await test.step("Connect stores the address and the key, then records the version", async () => {
    await panel.keyField.fill(whisparr.apiKey);
    await panel.connectButton.click();

    await expect(panel.connectButton).toHaveCount(0, { timeout: ANSWER_BUDGET_MS });
    await panel.connectionRow.click();
    await expect(
      page.getByText(`Connected to Whisparr ${PINNED_VERSION}.`, { exact: true }),
    ).toBeVisible();
    // A saved key is never handed back.
    await expect(panel.keyField).toHaveValue("");
    await expect
      .poll(storedConnection, {
        message: "Connect did not store the connection with its version",
        timeout: ANSWER_BUDGET_MS,
      })
      .toMatchObject({ address, keyIsSet: true, recordedVersion: PINNED_VERSION });
  });

  await test.step("the same Connect registers an address Whisparr reached, and it survives a reload", async () => {
    // Read off the route: the status settles last, and leaving the page before it does cancels the
    // registration.
    let registered;
    await expect
      .poll(
        async () => {
          registered = (await api.get(CALLBACK_STATUS_ROUTE)).json;
          return registered?.status;
        },
        {
          message: "Connect did not register the webhook",
          timeout: ANSWER_BUDGET_MS,
        },
      )
      .toBe("registered");
    await expect(
      page.getByText(`Whisparr reaches Cove at ${registered.coveAddress}.`),
    ).toBeVisible();

    // The Whisparr container cannot reach the port the browser uses, so the address registered has
    // to be one Cove found for itself.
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

  await test.step("the closed row warns about the address until a web address is saved", async () => {
    const closeRow = page.getByRole("button", {
      name: "Close Whisparr address and API key",
      exact: true,
    });
    await closeRow.click();
    await expect(cannotOpen).toContainText('so "Open in Whisparr" fails. Select Change');
    const example = /such as (http\S+)\.$/.exec(await cannotOpen.innerText())?.[1] ?? "";
    expect(example).toBe(`http://${new URL(baseUrl).hostname}:${new URL(address).port}`);

    await panel.connectionRow.click();
    await webAddress.fill(whisparr.baseUrl);
    await expect(cannotOpen).toHaveCount(0);
    await panel.saveButton.click();
    await expect(page.getByText("Settings saved.", { exact: true })).toBeVisible();

    await openPanel(page, baseUrl);
    await expect(webAddress).toHaveValue(whisparr.baseUrl);
    await closeRow.click();
    await expect(panel.connectionRow).toBeVisible();
    await expect(cannotOpen).toHaveCount(0);
    await panel.connectionRow.click();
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
