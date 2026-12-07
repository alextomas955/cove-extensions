// The whole settings page against a live Cove with a Whisparr instance running: the connection, the
// callback edit, the save bar and the reload.
//
// One test rather than several. The settings this writes are instance-global, so splitting the
// sequence into separate tests would either share one Cove between them - making the order they run
// in part of what is asserted - or pay for a second container stack to say the same thing.
//
// Its own Cove, for the same reason. The worker-shared harness is read by sibling spec files, and a
// saved connection would leak into theirs.
//
// Every "nothing was written" claim is read back through the extension's own settings route rather
// than off the page, because the page is what is under test.
import { test as base, expect, createApiClient } from "@cove-extensions/e2e";
import { startWhisparr } from "@cove-extensions/e2e/whisparr";
import { CALLBACK_STATUS_ROUTE, EXTENSION_ID, SETTINGS_ROUTE } from "../../lib/contract.mjs";
import { isolatedCoveFixture } from "../../lib/whisparr-sync-fixtures.mjs";

const PANEL_PATH = "/settings/whisparr-sync";
const STATUS_PATH = "/api/v5/system/status";

// The connection card's own heading, transcribed by hand from the shipped copy.
const CONNECTION_TITLE = "Connection";

// An address of the right shape that a save stores without testing it. The step that saves it puts
// the real address back afterwards.
const OTHER_ADDRESS = "http://whisparr-moved:6969";

// A cold container serving the extension bundle for the first time is slow rather than broken and
// raises no signal to wait on.
const ATTEMPT_BUDGET_MS = 60_000;
const ATTEMPTS = 3;

const test = base.extend({
  isolatedHarness: isolatedCoveFixture(),

  // On the isolated Cove's own network. Started here rather than through the shared `whisparr`
  // fixture, which binds to the worker harness this spec deliberately does not use.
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

// Twelve minutes: this starts a Cove, a Postgres and a Whisparr container before it asserts anything,
// and each is a cold boot.
test.setTimeout(12 * 60_000);

/**
 * Opens the panel and returns its controls.
 *
 * The path is not one of the host's own routes. The host carries the unknown key only until it
 * finishes loading extensions, then answers a load that produced no matching tab by switching to its
 * first built-in tab and rewriting the address. Nothing after that rewrite can reach this panel, and
 * only a fresh navigation recovers it.
 */
async function openPanel(page, baseUrl) {
  const addressField = page.getByPlaceholder("http://whisparr:6969");
  for (let attempt = 1; attempt <= ATTEMPTS; attempt++) {
    await page.goto(`${baseUrl}${PANEL_PATH}`);
    const rendered = await addressField
      .waitFor({ state: "visible", timeout: ATTEMPT_BUDGET_MS })
      .then(() => true)
      .catch(() => false);
    if (rendered) break;
  }
  await expect(
    addressField,
    `the connection panel never rendered across ${ATTEMPTS} navigation(s); the page is now at ${page.url()}`,
  ).toBeVisible();

  return {
    addressField,
    keyField: connectionSection(page).locator('input[type="password"]'),
    callbackField: page.getByLabel("Callback address"),
    behaviorField: page.getByLabel("Replacement files"),
    testButton: page.getByRole("button", { name: "Test connection" }),
    saveButton: page.getByRole("button", { name: "Save changes" }),
    discardButton: page.getByRole("button", { name: "Discard" }),
    saveBar: saveBarIn(page),
    registerButton: page.getByRole("button", { name: "Register in Whisparr" }),
    // The name carries the reason the control names when it is unavailable, so it is matched from
    // the front rather than whole.
    syncButton: page.getByRole("button", { name: /^Sync library to Whisparr/ }),
  };
}

/** The connection card, which the fields this spec edits are drawn inside. */
function connectionSection(page) {
  return page
    .locator("section")
    .filter({ has: page.getByRole("heading", { name: CONNECTION_TITLE, exact: true }) });
}

/**
 * The save bar, located by the pair of controls only it holds.
 *
 * It has no role and no fixed text of its own, and no other section of this page draws a Discard.
 * Every ancestor of the pair matches too, and each of them matches only while the bar is drawn; the
 * innermost is taken so the locator resolves to one element.
 */
function saveBarIn(page) {
  return page
    .locator("div")
    .filter({ has: page.getByRole("button", { name: "Save changes" }) })
    .filter({ has: page.getByRole("button", { name: "Discard" }) })
    .last();
}

/** The version an instance reports about itself, asked directly rather than through the extension. */
async function reportedVersion(whisparr) {
  const status = await whisparr.api.get(STATUS_PATH);
  expect(status.status, `the fixture did not answer ${STATUS_PATH}`).toBe(200);
  return status.json.version;
}

/**
 * A value planted on the window that a page load destroys.
 *
 * Reloading is the assertion, and it is one nothing on the page reports. A marker that is gone
 * afterwards is the load having happened; a marker still there is it not having happened.
 */
const MARKER = "__coveSettingsSliceMarker";
const plantMarker = (page) => page.evaluate((name) => (window[name] = 1), MARKER);

/**
 * The planted value, or undefined once the page has navigated away from the context holding it.
 *
 * A read that lands while the reload is in flight is torn down with the context it was running in,
 * and that teardown is the very event this reads for - so it answers undefined rather than throwing.
 * Any other failure still throws: a page that broke some other way must not read as a page that
 * reloaded.
 */
const readMarker = (page) =>
  page
    .evaluate((name) => window[name], MARKER)
    .catch((cause) => {
      if (/Execution context was destroyed/i.test(cause?.message ?? "")) {
        return undefined;
      }
      throw cause;
    });

test("the connection, the callback address and the replacement behaviour save independently, and no save reloads", async ({
  page,
  baseUrl,
  isolatedHarness,
  whisparr,
}) => {
  const owner = createApiClient(
    () => baseUrl,
    () => isolatedHarness.token,
  );
  const storedSettings = async () => {
    const read = await owner.get(SETTINGS_ROUTE);
    expect(read.status, `GET ${SETTINGS_ROUTE} answered: ${read.text.slice(0, 300)}`).toBe(200);
    return read.json;
  };

  const version = await reportedVersion(whisparr);
  const address = whisparr.internalBaseUrl;

  const panel = await openPanel(page, baseUrl);

  await test.step("connecting stores the address and the key", async () => {
    await panel.addressField.fill(address);
    await panel.keyField.fill(whisparr.apiKey);
    await panel.testButton.click();
    await expect(
      page.getByText(`Connected to Whisparr ${version}`, { exact: false }),
      `the panel never reported ${version} for ${address}`,
    ).toBeVisible({ timeout: ATTEMPT_BUDGET_MS });

    await panel.saveButton.click();
    await expect(page.getByText("Settings saved.", { exact: true })).toBeVisible({
      timeout: ATTEMPT_BUDGET_MS,
    });

    const stored = await storedSettings();
    expect(stored.connection.address).toBe(address);
    expect(stored.connection.keyIsSet).toBe(true);
  });

  await test.step("testing the connection as stored records the version the two lines report", async () => {
    // The key field is blank now, and correctly so: a saved key is never handed back to the browser.
    // Pressing Test in that state asks about the stored connection, which is the only test whose
    // answer updates the recorded version.
    await expect(panel.keyField).toHaveValue("");
    await panel.testButton.click();

    await expect(
      page.getByText(`Whisparr reported ${version} · verified`, { exact: false }),
      "a test against the stored address did not record the version the recorded line reports",
    ).toHaveCount(1, { timeout: ATTEMPT_BUDGET_MS });
    // The second line, which measures something else and is never merged into the first.
    await expect(page.getByText("Whisparr last reachable", { exact: false })).toBeVisible();
    const stored = await storedSettings();
    expect(
      stored.connection.recordedVersion,
      "the test against the stored address recorded no version",
    ).toBe(version);
  });

  await test.step("a callback address edit survives a reload", async () => {
    const editedCallbackHost = isolatedHarness.internalBaseUrl;
    const before = await panel.callbackField.inputValue();
    expect(before, "the callback field never took the address the server built").toContain(
      "/callback",
    );

    await panel.callbackField.fill(`${editedCallbackHost}/api/extensions/${EXTENSION_ID}/callback`);
    await panel.registerButton.click();

    // Read back through the extension's own route rather than off the field. The hook leaves an
    // edited field alone until a registration answers, so a field still showing the edited host is
    // the text this step typed and says nothing about what was stored. A registration that never
    // answered would pass that reading and fail only at the reload below, naming the reload rather
    // than the write that did not land.
    await expect
      .poll(
        async () => {
          const read = await owner.get(CALLBACK_STATUS_ROUTE);
          return read.status === 200 ? read.json.copyableAddress : `HTTP ${read.status}`;
        },
        {
          message: "the registration did not store the edited callback host",
          timeout: ATTEMPT_BUDGET_MS,
        },
      )
      .toMatch(new RegExp(`^${editedCallbackHost}/`));

    const reloaded = await openPanel(page, baseUrl);
    await expect(
      reloaded.callbackField,
      "the edited callback host did not survive a fresh load",
    ).toHaveValue(new RegExp(`^${editedCallbackHost}/`), { timeout: ATTEMPT_BUDGET_MS });
  });

  await test.step("a save that changes only the connection does not reload", async () => {
    const after = await openPanel(page, baseUrl);
    await expect(after.addressField).toHaveValue(address, { timeout: ATTEMPT_BUDGET_MS });

    // This load holds what is stored and has reported no save of its own, so there is nothing to
    // offer and no bar at all. That is what a control saying it had nothing to save has become.
    await expect(
      after.saveBar,
      "a form matching what is stored still drew the save bar",
    ).toHaveCount(0);

    // A trailing slash would not do: that is not an edit, so nothing would become unsaved and the
    // step would assert nothing. Re-entering the key is a real write.
    await plantMarker(page);
    await after.keyField.fill(whisparr.apiKey);
    await expect(after.saveBar).toBeVisible();
    await expect(
      page.getByText("The API key is not saved yet.", { exact: true }),
      "the bar appeared without naming the field that is unsaved",
    ).toBeVisible();

    await after.saveButton.click();
    await expect(page.getByText("Settings saved.", { exact: true })).toBeVisible({
      timeout: ATTEMPT_BUDGET_MS,
    });

    expect(await readMarker(page), "a save of the connection reloaded the page").toBe(1);
  });

  await test.step("a save of the replacement behaviour alone writes neither connection", async () => {
    const after = await openPanel(page, baseUrl);
    const before = await storedSettings();
    const otherBehavior = before.upgradeBehavior === "replace" ? "add" : "replace";

    await after.behaviorField.selectOption(otherBehavior);
    await expect(
      page.getByText("The replacement-file behaviour is not saved yet.", { exact: true }),
    ).toBeVisible();
    await after.saveButton.click();
    await expect(page.getByText("Settings saved.", { exact: true })).toBeVisible({
      timeout: ATTEMPT_BUDGET_MS,
    });

    const stored = await storedSettings();
    expect(stored.upgradeBehavior, "the behaviour the save named was not stored").toBe(
      otherBehavior,
    );
    // One form holds the connection and this setting, so a save of the setting alone is where a write
    // of the stored connection alongside it would show.
    expect(stored.connection.address, "a behaviour save wrote the address").toBe(
      before.connection.address,
    );
    expect(stored.connection.keyIsSet, "a behaviour save wrote the key").toBe(
      before.connection.keyIsSet,
    );
  });

  await test.step("an address save with the key field blank leaves the stored key set", async () => {
    const after = await openPanel(page, baseUrl);
    const before = await storedSettings();
    expect(before.connection.keyIsSet, "there is no stored key for this step to keep").toBe(true);
    // The stored key is never handed back, so the field is blank on every load. Saving from here is
    // what asks for it to be kept.
    await expect(after.keyField).toHaveValue("");

    await after.addressField.fill(OTHER_ADDRESS);
    // The bar drops its report of the last save at the first edit, so the sentence below is this
    // save's and not the one before it.
    await expect(
      page.getByText("The Whisparr address is not saved yet.", { exact: true }),
    ).toBeVisible();
    await after.saveButton.click();
    await expect(page.getByText("Settings saved.", { exact: true })).toBeVisible({
      timeout: ATTEMPT_BUDGET_MS,
    });

    const moved = await storedSettings();
    expect(moved.connection.address, "the address the save named was not stored").toBe(
      OTHER_ADDRESS,
    );
    expect(moved.connection.keyIsSet, "a blank key field cleared the stored key").toBe(true);

    // Back to the address the steps above stored, which says the same thing a second time and
    // leaves the settings as this spec found them.
    await after.addressField.fill(address);
    await expect(
      page.getByText("The Whisparr address is not saved yet.", { exact: true }),
    ).toBeVisible();
    await after.saveButton.click();
    await expect(page.getByText("Settings saved.", { exact: true })).toBeVisible({
      timeout: ATTEMPT_BUDGET_MS,
    });

    const restored = await storedSettings();
    expect(restored.connection.address, "the address was not put back").toBe(address);
    expect(restored.connection.keyIsSet, "a blank key field cleared the stored key").toBe(true);
  });

  await test.step("discarding an unsaved address edit puts the stored address back", async () => {
    const after = await openPanel(page, baseUrl);
    await expect(after.addressField).toHaveValue(address, { timeout: ATTEMPT_BUDGET_MS });

    await after.addressField.fill(OTHER_ADDRESS);
    await expect(
      page.getByText("The Whisparr address is not saved yet.", { exact: true }),
      "the bar did not name the address as the unsaved change",
    ).toBeVisible();

    await after.discardButton.click();
    await expect(
      after.addressField,
      "discarding left the unsaved address in the field",
    ).toHaveValue(address);
    await expect(after.saveBar).toHaveCount(0);
  });

  await test.step("the page's last control is reachable at full scroll while the bar is shown", async () => {
    const after = await openPanel(page, baseUrl);
    await after.keyField.fill(whisparr.apiKey);
    await expect(after.saveBar).toBeVisible();

    // Every scrollable ancestor to its end. The bar is fixed to the foot of the viewport, so the
    // foot of the page is the one place it can cover something.
    await after.syncButton.evaluate((el) => {
      for (let node = el.parentElement; node !== null; node = node.parentElement) {
        if (node.scrollHeight > node.clientHeight) node.scrollTop = node.scrollHeight;
      }
      const root = document.scrollingElement;
      if (root !== null) root.scrollTop = root.scrollHeight;
    });

    // Polled, because a page that scrolls smoothly is still moving when the scroll is asked for.
    // What is over the control is read from the document itself: the bar is drawn above everything
    // on the page, so a box that overlaps it would take the press.
    await expect
      .poll(
        () =>
          after.syncButton.evaluate((el) => {
            const box = el.getBoundingClientRect();
            const over = document.elementFromPoint(
              box.left + box.width / 2,
              box.top + box.height / 2,
            );
            return over === el || el.contains(over) ? "the control" : (over?.textContent ?? "");
          }),
        {
          message: "something else took the middle of the page's last control at full scroll",
          timeout: ATTEMPT_BUDGET_MS,
        },
      )
      .toBe("the control");

    // Nothing here was saved, and discarding leaves the settings as the steps above left them.
    await after.discardButton.click();
    await expect(after.saveBar).toHaveCount(0);
  });
});
