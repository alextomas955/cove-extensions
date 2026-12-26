// What the settings page takes from the stylesheet Cove serves. The page's own reads are answered
// here, so no Whisparr is started.
import {
  healthWarning,
  SETUP_READY,
  STORED_SETTINGS,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import { extensionRoute, SETTINGS_PAGE_PATH } from "../../lib/contract.mjs";
import { visit } from "../../lib/steps.mjs";
import { expect, test } from "../../lib/whisparr-sync-fixtures.mjs";

const WARNING = "No download client is available";

// The underline is a class the host stylesheet has to declare. The link sits right after the
// message's own text, so the underline is what tells the two apart.
test("a Whisparr health message's Wiki link is underlined, so it is not told from the message by colour alone", async ({
  page,
  baseUrl,
}) => {
  await page.route(`**${extensionRoute("settings")}`, (route) =>
    route.fulfill({ json: STORED_SETTINGS }),
  );
  await page.route(`**${extensionRoute("setup")}`, (route) => route.fulfill({ json: SETUP_READY }));
  await page.route(`**${extensionRoute("whisparr-health")}`, (route) =>
    route.fulfill({
      json: healthWarning(
        WARNING,
        "https://wiki.invalid/whisparr/system#no-download-client-is-available",
      ),
    }),
  );

  const reports = page.getByRole("button", { name: "Whisparr reports 1 message", exact: true });
  await visit(page, baseUrl, SETTINGS_PAGE_PATH, reports, "the settings page");
  await reports.click();

  const status = page.getByRole("region", { name: "Status", exact: true });
  await expect(status.getByText(WARNING, { exact: true })).toBeVisible();
  await expect(status.getByRole("link", { name: /^Wiki/ })).toHaveCSS(
    "text-decoration-line",
    "underline",
  );
});
