// A file that Whisparr reports and Cove cannot import, from the bar on the settings page to its import.
import { expect } from "@cove-extensions/e2e";
import { videoPathsIn } from "@cove-extensions/e2e/cove-api";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";
import { visit } from "@cove-extensions/e2e/visit";
import { randomUUID } from "node:crypto";

import {
  REVIEW,
  TRY_AGAIN,
  WAITING_HREF,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  IMPORT_CARDS,
  IMPORT_IMPORTED,
  IMPORT_THESE_FILES,
} from "../../../src/WhisparrSync.Ui/src/settings/not-imported-files/importCopy.ts";
import {
  thingsAreWaiting,
  WAITING_ALL_DONE,
} from "../../../src/WhisparrSync.Ui/src/settings/waiting/waitingCopy.ts";
import { test } from "../../lib/connected-fixture.mjs";
import {
  COVE_ROOT,
  SETTINGS_PAGE_PATH,
  WAITING_COUNT_ROUTE,
  WHISPARR_ROOT,
} from "../../lib/contract.mjs";
import {
  callbackSecret,
  deliver,
  deliveryNaming,
  sizeOnDisk,
  whisparrCaller,
} from "../../lib/delivery-steps.mjs";

// The first page that a new Cove serves waits for a cold start.
const COUNT_READ_BUDGET_MS = 90_000;

/** An absent bar proves nothing until the settings page has read how many files wait. */
async function filesWaitingAfterOpening(page, baseUrl) {
  const [read] = await Promise.all([
    page.waitForResponse((response) => response.url().includes(WAITING_COUNT_ROUTE), {
      timeout: COUNT_READ_BUDGET_MS,
    }),
    visit(
      page,
      `${baseUrl}${SETTINGS_PAGE_PATH}`,
      page.getByRole("region", { name: "Settings", exact: true }),
      "the settings page",
    ),
  ]);
  return (await read.json()).files;
}

/** Gives a call that reports, as Whisparr, the file at `tail` below its root folder with a size. */
async function reporterFor({ api, isolatedCove, tail }) {
  const asWhisparr = whisparrCaller(() => isolatedCove.baseUrl, {
    secret: await callbackSecret(api),
  });
  return (size) =>
    deliver(
      asWhisparr,
      deliveryNaming({ path: `${WHISPARR_ROOT}/${tail}`, size }),
      "the callback refused the delivery",
    );
}

/** The row of a file, in the card that says what to do about it. */
function rowIn(page, card, tail) {
  return page
    .getByRole("region", { name: IMPORT_THESE_FILES, exact: true })
    .getByRole("listitem", { name: card.heading, exact: true })
    .getByRole("listitem", { name: `${WHISPARR_ROOT}/${tail}`, exact: true });
}

// A delivery is inbound, so the setup check gates nothing here, and the library has to start empty.
test.use({ setupReady: false, stashdbStub: true });

test("the bar leads to a file Cove could not take, and goes once that file is delivered again and taken", async ({
  isolatedCove,
  baseUrl,
  connected,
  page,
}) => {
  const { api } = connected;
  const tail = `${randomUUID()}.mp4`;
  const report = await reporterFor({ api, isolatedCove, tail });
  const review = page.getByRole("button", { name: REVIEW, exact: true });

  expect(await filesWaitingAfterOpening(page, baseUrl)).toBe(0);
  await expect(review).toHaveCount(0);

  await report(4096);
  expect(await filesWaitingAfterOpening(page, baseUrl)).toBe(1);
  await expect(
    page.getByRole("region", {
      name: thingsAreWaiting({ count: 1, atLeast: false }),
      exact: true,
    }),
  ).toContainText("1 file not imported");
  await review.click();
  await expect(rowIn(page, IMPORT_CARDS.libraryPaths, tail)).toBeVisible();

  const covePath = await placeVideoUnregistered(isolatedCove, {
    destPath: `${COVE_ROOT}/${tail}`,
  });
  await report(await sizeOnDisk(isolatedCove, covePath));
  expect(await videoPathsIn(api)).toEqual([covePath]);

  expect(await filesWaitingAfterOpening(page, baseUrl)).toBe(0);
  await expect(review).toHaveCount(0);
});

test("Try again imports a file as soon as it is in a library path", async ({
  isolatedCove,
  baseUrl,
  connected,
  page,
}) => {
  const { api } = connected;
  const tail = `${randomUUID()}.mp4`;
  const report = await reporterFor({ api, isolatedCove, tail });
  const outsideTheLibrary = await placeVideoUnregistered(isolatedCove, {
    destPath: `/tmp/${randomUUID()}/${tail}`,
  });
  await report(await sizeOnDisk(isolatedCove, outsideTheLibrary));

  const row = rowIn(page, IMPORT_CARDS.libraryPaths, tail);
  await visit(page, `${baseUrl}${WAITING_HREF}`, row, "the list of files");
  expect(await videoPathsIn(api)).toEqual([]);

  const covePath = await placeVideoUnregistered(isolatedCove, {
    destPath: `${COVE_ROOT}/${tail}`,
  });
  await row
    .getByRole("button", { name: `${TRY_AGAIN} ${WHISPARR_ROOT}/${tail}`, exact: true })
    .click();

  // The card loses its heading with its last file, so the row is found by its path alone.
  const imported = page.getByRole("listitem", { name: `${WHISPARR_ROOT}/${tail}`, exact: true });
  await expect(imported.getByText(IMPORT_IMPORTED, { exact: true })).toBeVisible({
    timeout: 30_000,
  });
  await expect(page.getByText(WAITING_ALL_DONE, { exact: true })).toBeVisible();
  expect(await videoPathsIn(api)).toEqual([covePath]);
});
