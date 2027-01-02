// @ts-check
// The page with everything that waits for the user. Its reads are answered here, so no Whisparr is
// started.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import {
  SETUP_READY,
  STORED_SETTINGS,
  STUCK_SCENE,
  stuckDownload,
} from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import {
  REVIEW,
  TRY_AGAIN,
  WAITING_HREF,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  IMPORT_CARDS,
  IMPORT_DISMISS,
  IMPORT_IMPORTED,
  IMPORT_SCAN_TITLE,
  IMPORT_SOME_FILES,
  IMPORT_THESE_FILES,
} from "../../../src/WhisparrSync.Ui/src/settings/not-imported-files/importCopy.ts";
import { BACK_TO_SETTINGS } from "../../../src/WhisparrSync.Ui/src/settings/settingsCopy.ts";
import { STUCK_TITLE } from "../../../src/WhisparrSync.Ui/src/settings/stuck-downloads/stuckCopy.ts";
import { WAITING_ALL_DONE } from "../../../src/WhisparrSync.Ui/src/settings/waiting/waitingCopy.ts";
import { SETTINGS_PAGE_PATH } from "../../lib/contract.mjs";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { test } from "../../lib/whisparr-sync-fixtures.mjs";

/** @import { Page } from "@cove-extensions/e2e" */
/** @import { ImportBannerPathLine, ImportBannerView, ImportRetryResult, StuckDownload, WaitingCount } from "../../../src/WhisparrSync.Ui/src/wire/index.ts" */

const ROOT = "/media";
const NOT_IN_A_LIBRARY_PATH = `${ROOT}/Harbor Lane/Night Ferry.mp4`;
const NOT_IN_A_ROOT_FOLDER = `${ROOT}/Northlight/Low Tide.mp4`;

/** @type {ImportBannerView} */
const NO_FILES = { roots: [], recordsContained: 0 };

/**
 * @param {ImportBannerPathLine[]} newestPaths
 * @returns {ImportBannerView}
 */
function listing(newestPaths) {
  return {
    roots: [{ root: ROOT, countSinceLastSuccess: newestPaths.length, newestPaths }],
    recordsContained: 0,
  };
}

/**
 * Answers what the settings page and the page behind its bar read, from `held`, which a test changes as
 * the server would.
 *
 * @param {Page} page
 * @param {{ count: WaitingCount, files: ImportBannerView, downloads: StuckDownload[] }} held
 */
async function answerFrom(page, held) {
  await answerRoute(page, "GET", "settings", () => STORED_SETTINGS);
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", "waiting/count", () => held.count);
  await answerRoute(page, "GET", "import/banner", () => held.files);
  await answerRoute(page, "GET", "downloads/stuck", () => ({
    count: held.downloads.length,
    downloads: held.downloads,
    mayDeleteFiles: false,
  }));
}

test("the bar leads to both lists on one page, and an imported file leaves every count", async ({
  page,
  baseUrl,
}) => {
  /** @type {ImportBannerPathLine} */
  const other = {
    path: NOT_IN_A_ROOT_FOLDER,
    cause: "outsideWhisparrRootFolders",
    canRetry: true,
    hasSceneId: true,
  };
  const held = {
    count: { downloads: 1, files: 2, hasUnlistedFiles: false },
    files: listing([
      {
        path: NOT_IN_A_LIBRARY_PATH,
        cause: "notFoundUnderAnyRoot",
        canRetry: true,
        hasSceneId: true,
      },
      other,
    ]),
    downloads: [stuckDownload()],
  };
  await answerFrom(page, held);
  await answerRoute(
    page,
    "POST",
    "import/banner/retry",
    /** @returns {ImportRetryResult} */
    () => {
      held.count = { ...held.count, files: 1 };
      held.files = listing([other]);
      return { outcome: "inLibrary", banner: held.files };
    },
  );

  const bar = page.getByRole("region", { name: "3 things are waiting for you", exact: true });
  await visit(page, `${baseUrl}${SETTINGS_PAGE_PATH}`, bar, "the settings page");
  await expect(bar).toContainText("1 download, 2 files not imported");
  await bar.getByRole("button", { name: REVIEW, exact: true }).click();

  const downloads = page.getByRole("region", { name: STUCK_TITLE, exact: true });
  const files = page.getByRole("region", { name: IMPORT_THESE_FILES, exact: true });
  await expect(downloads.getByRole("listitem", { name: STUCK_SCENE.title })).toBeVisible();
  for (const { card, path } of [
    { card: IMPORT_CARDS.libraryPaths, path: NOT_IN_A_LIBRARY_PATH },
    { card: IMPORT_CARDS.rootFolders, path: NOT_IN_A_ROOT_FOLDER },
  ]) {
    await expect(
      files
        .getByRole("listitem", { name: card.heading, exact: true })
        .getByRole("listitem", { name: path, exact: true }),
    ).toBeVisible();
  }

  // Cove's router listens to the address, so the link must move the page and leave the address alone.
  await page.getByRole("link", { name: "2 files not imported", exact: true }).click();
  await expect(files).toBeFocused();
  await expect(files).toBeInViewport();
  expect(new URL(page.url()).pathname + new URL(page.url()).search).toBe(WAITING_HREF);

  await files
    .getByRole("button", { name: `${TRY_AGAIN} ${NOT_IN_A_LIBRARY_PATH}`, exact: true })
    .click();
  await expect(
    files
      .getByRole("listitem", { name: NOT_IN_A_LIBRARY_PATH, exact: true })
      .getByText(IMPORT_IMPORTED, { exact: true }),
  ).toBeVisible();
  await expect(page.getByRole("link", { name: "1 file not imported", exact: true })).toBeVisible();

  await page.getByRole("button", { name: BACK_TO_SETTINGS, exact: true }).click();
  await expect(
    page.getByRole("region", { name: "2 things are waiting for you", exact: true }),
  ).toContainText("1 download, 1 file not imported");
});

test("files that Cove does not list are announced as at least one, and go once they are dismissed", async ({
  page,
  baseUrl,
}) => {
  const held = {
    count: { downloads: 0, files: 0, hasUnlistedFiles: true },
    files: { ...NO_FILES, recordsContained: 2 },
    downloads: [],
  };
  await answerFrom(page, held);
  await answerRoute(page, "POST", "import/banner/dismiss", () => {
    held.count = { ...held.count, hasUnlistedFiles: false };
    held.files = NO_FILES;
    return held.files;
  });

  const bar = page.getByRole("region", {
    name: "At least 1 thing is waiting for you",
    exact: true,
  });
  await visit(page, `${baseUrl}${SETTINGS_PAGE_PATH}`, bar, "the settings page");
  await expect(bar).toContainText("At least 1 file not imported");
  await bar.getByRole("button", { name: REVIEW, exact: true }).click();

  const files = page.getByRole("region", { name: IMPORT_SOME_FILES, exact: true });
  await expect(files).toContainText("At least 1 waiting");
  const scan = files.getByRole("listitem", { name: IMPORT_SCAN_TITLE, exact: true });
  await expect(scan.getByRole("link")).toBeVisible();
  // No download waits, so the page does not explain an empty list of them.
  await expect(page.getByRole("region", { name: STUCK_TITLE, exact: true })).toHaveCount(0);

  await files.getByRole("button", { name: IMPORT_DISMISS, exact: true }).click();
  await page
    .getByRole("dialog", { name: IMPORT_DISMISS, exact: true })
    .getByRole("button", { name: IMPORT_DISMISS, exact: true })
    .click();
  await expect(page.getByText(WAITING_ALL_DONE, { exact: true })).toBeVisible();
  await expect(files).toHaveCount(0);

  await page.getByRole("button", { name: BACK_TO_SETTINGS, exact: true }).last().click();
  await expect(page.getByRole("region", { name: "Settings", exact: true })).toBeVisible();
  await expect(page.getByRole("button", { name: REVIEW, exact: true })).toHaveCount(0);
});
