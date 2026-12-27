import { expect } from "@cove-extensions/e2e";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";
import { visit } from "@cove-extensions/e2e/visit";
import { randomUUID } from "node:crypto";

import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import {
  COVE_ROOT,
  IMPORT_BANNER_ROUTE,
  SETTINGS_PAGE_PATH,
  WHISPARR_ROOT,
} from "../../lib/contract.mjs";
import { videoPathsIn } from "../../lib/cove-videos.mjs";
import {
  callbackSecret,
  deliver,
  deliveryNaming,
  sizeOnDisk,
  whisparrCaller,
} from "../../lib/delivery-steps.mjs";

const BANNER_HEADING = "Cove did not import these files from Whisparr";

const BANNER_READ_BUDGET_MS = 90_000;

/**
 * Opens the settings panel and answers the roots the page was told of. The page reads them once per
 * load, and an absent banner proves nothing until that read has landed.
 */
async function rootsAfterOpening(page, baseUrl) {
  const [read] = await Promise.all([
    page.waitForResponse((response) => response.url().includes(IMPORT_BANNER_ROUTE), {
      timeout: BANNER_READ_BUDGET_MS,
    }),
    visit(
      page,
      `${baseUrl}${SETTINGS_PAGE_PATH}`,
      page.getByRole("region", { name: "Settings", exact: true }),
      "the settings page",
    ),
  ]);
  return (await read.json()).roots;
}

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// A delivery is inbound, so the setup check gates nothing here, and the library has to start empty.
test.use({ setupReady: false, stashdbStub: true });

test("the banner names a file Cove could not take, and goes once that file is delivered again and taken", async ({
  isolatedCove,
  baseUrl,
  connected,
  page,
}) => {
  const { api } = connected;
  const banner = page.getByRole("region", { name: BANNER_HEADING });
  const asWhisparr = whisparrCaller(() => isolatedCove.baseUrl, {
    secret: await callbackSecret(api),
  });
  const tail = `${randomUUID()}.mp4`;
  const deliverFile = (size) =>
    deliver(
      asWhisparr,
      deliveryNaming({ path: `${WHISPARR_ROOT}/${tail}`, size }),
      "the callback refused the delivery",
    );

  expect(await rootsAfterOpening(page, baseUrl)).toEqual([]);
  await expect(banner).toHaveCount(0);

  await deliverFile(4096);
  await rootsAfterOpening(page, baseUrl);
  await expect(banner).toContainText("Not found in a library path");
  await expect(banner).toContainText(`${WHISPARR_ROOT}/${tail}`);

  const covePath = await placeVideoUnregistered({
    container: isolatedCove.container,
    destPath: `${COVE_ROOT}/${tail}`,
  });
  await deliverFile(await sizeOnDisk(isolatedCove, covePath));
  expect(await videoPathsIn(api)).toEqual([covePath]);

  expect(await rootsAfterOpening(page, baseUrl)).toEqual([]);
  await expect(banner).toHaveCount(0);
});
