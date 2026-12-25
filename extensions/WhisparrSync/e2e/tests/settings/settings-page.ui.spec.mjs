// What the settings page takes from the stylesheet Cove serves. The page's own reads are answered
// here, so no Whisparr is started.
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
    route.fulfill({
      json: {
        upgradeBehavior: "add",
        webAddress: "",
        linkAfterScan: false,
        connection: {
          address: "http://whisparr.invalid:6969",
          keyIsSet: true,
          recordedVersion: null,
          lastReachableAtUtc: null,
        },
      },
    }),
  );
  await page.route(`**${extensionRoute("setup")}`, (route) =>
    route.fulfill({
      json: {
        ready: true,
        checkedAtUtc: "2026-01-01T00:00:00Z",
        items: [
          { kind: "connection", state: "passed", subject: null, reason: null, agreement: null },
        ],
      },
    }),
  );
  await page.route(`**${extensionRoute("whisparr-health")}`, (route) =>
    route.fulfill({
      json: {
        outcome: "read",
        messages: [
          {
            level: "warning",
            message: WARNING,
            wikiUrl: "https://wiki.invalid/whisparr/system#no-download-client-is-available",
          },
        ],
      },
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
