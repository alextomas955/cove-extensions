// @ts-check
// What the settings page takes from Cove: the bundle Cove loads, and the stylesheet it serves. No
// Whisparr is started.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  healthWarning,
  SETUP_READY,
  STORED_SETTINGS,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import { CONNECT_ADDRESS_HELPER } from "../../../src/WhisparrSync.Ui/src/settings/connection/connectionCopy.ts";
import { NEW_VIDEO_ADD_AND_LINK } from "../../../src/WhisparrSync.Ui/src/settings/settingsCopy.ts";
import { SETTINGS_PAGE_PATH } from "../../lib/contract.mjs";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { test } from "../../lib/whisparr-sync-fixtures.mjs";

const WARNING = "No download client is available";

// Cove draws the tab, the heading and the description from the manifest alone, so only a sentence
// of the panel's own shows that the bundle ran.
//
// `@smoke` - part of the selection permissions.spec.mjs explains.
test(
  "the settings tab renders this extension's own panel",
  { tag: "@smoke" },
  async ({ page, baseUrl }) => {
    await visit(
      page,
      `${baseUrl}${SETTINGS_PAGE_PATH}`,
      page.getByText(CONNECT_ADDRESS_HELPER, { exact: true }),
      "the settings panel",
    );
  },
);

// The page's reads are answered here. The underline is a class Cove's stylesheet has to declare.
// The link sits right after the message's own text, so the underline is what tells the two apart.
test("a Whisparr health message's Wiki link is underlined, so it is not told from the message by colour alone", async ({
  page,
  baseUrl,
}) => {
  await answerRoute(page, "GET", "settings", () => STORED_SETTINGS);
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", "whisparr-health", () =>
    healthWarning(WARNING, "https://wiki.invalid/whisparr/system#no-download-client-is-available"),
  );

  const reports = page.getByRole("button", { name: "Whisparr reports 1 message", exact: true });
  await visit(page, `${baseUrl}${SETTINGS_PAGE_PATH}`, reports, "the settings page");
  await reports.click();

  const status = page.getByRole("region", { name: "Status", exact: true });
  await expect(status.getByText(WARNING, { exact: true })).toBeVisible();
  await expect(status.getByRole("link", { name: /^Wiki/ })).toHaveCSS(
    "text-decoration-line",
    "underline",
  );
});

test("the page's last control is clear of the save bar at full scroll", async ({
  page,
  baseUrl,
}) => {
  await answerRoute(page, "GET", "settings", () => STORED_SETTINGS);
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  const edited = page.getByRole("radio", { name: NEW_VIDEO_ADD_AND_LINK, exact: true });
  await visit(page, `${baseUrl}${SETTINGS_PAGE_PATH}`, edited, "the settings page");
  await edited.click();

  // The save bar goes last in the page, so the button just before its own is the page's last.
  const lastControl = page
    .getByRole("button", { name: "Discard", exact: true })
    .locator("xpath=preceding::button[1]");
  await lastControl.evaluate((element) => {
    for (let node = element.parentElement; node !== null; node = node.parentElement) {
      node.scrollTop = node.scrollHeight;
    }
  });

  // Polled, because a page that scrolls smoothly is still moving when the scroll is asked for.
  await expect
    .poll(
      () =>
        lastControl.evaluate((element) => {
          const box = element.getBoundingClientRect();
          // Its lower edge is what a bar at the bottom covers first.
          const over = document.elementFromPoint(box.left + box.width / 2, box.bottom - 2);
          return element.contains(over) ? "the control" : (over?.textContent ?? "");
        }),
      { message: "something else is drawn over the page's last control at full scroll" },
    )
    .toBe("the control");
});
