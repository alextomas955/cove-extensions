// Deliveries for a scene Cove already holds: the same file again, a different file under each
// upgrade behavior, and a file an earlier upgrade detached.
import { randomUUID } from "node:crypto";

import { expect, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { SETTINGS_ROUTE, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import {
  callbackSecret,
  chooseUpgradeBehavior,
  deliver,
  deliveredRemoteId,
  deliveryNaming,
  placeForDelivery,
  videoDetail,
  videosIn,
  whisparrCaller,
} from "../../lib/steps.mjs";

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// A delivery is inbound, so the setup check gates nothing here, and the library has to start empty.
test.use({ setupReady: false });

test("a later delivery for a held scene keeps the user's item and title, and removes no file from disk", async ({
  isolatedCove,
  connected,
}) => {
  const { api } = connected;

  // With no metadata source Cove's own merge cannot write the identity, so the extension has to.
  const config = await api.get("/api/system/config");
  expect(config.json?.scraping?.metadataServers, "a metadata source is configured").toEqual([]);

  const settings = await api.get(SETTINGS_ROUTE);
  expect(settings.json?.upgradeBehavior, "the default upgrade behavior is not add").toBe("add");

  const asWhisparr = whisparrCaller(() => isolatedCove.baseUrl, {
    secret: await callbackSecret(api),
  });

  /** Delivers `file` and answers the one video Cove then holds. */
  async function videoAfterDelivering(file, which) {
    await deliver(
      asWhisparr,
      deliveryNaming({ path: file.reportedPath, size: file.size }),
      `${which} was refused`,
    );
    const videos = await videosIn(api);
    expect(videos, `Cove does not hold exactly one video after ${which}`).toHaveLength(1);
    return await videoDetail(api, videos[0].id);
  }

  const pathsOf = (video) => video.files.map((file) => file.path).sort();

  expect(await videosIn(api), "Cove already held a video").toEqual([]);

  const first = await placeForDelivery(isolatedCove);
  const { id } = await videoAfterDelivering(first, "the first delivery");

  const title = `a title the user chose ${randomUUID()}`;
  const titled = await api.put(`/api/videos/${String(id)}`, { title });
  expect(titled.json?.title, `setting the title answered: ${titled.text.slice(0, 300)}`).toBe(
    title,
  );

  const identity = [{ endpoint: STASHDB_ENDPOINT, remoteId: deliveredRemoteId() }];
  const kept = { id, title, remoteIds: identity };

  const redelivered = await videoAfterDelivering(first, "the same file again");
  expect(redelivered).toMatchObject(kept);
  expect(pathsOf(redelivered)).toEqual([first.covePath]);

  const second = await placeForDelivery(isolatedCove);
  const added = await videoAfterDelivering(second, "an upgrade that adds");
  expect(added).toMatchObject(kept);
  expect(pathsOf(added)).toEqual([first.covePath, second.covePath].sort());

  expect(await chooseUpgradeBehavior(api, "replace")).toBe("replace");

  const third = await placeForDelivery(isolatedCove);
  const replaced = await videoAfterDelivering(third, "an upgrade that replaces");
  expect(replaced).toMatchObject(kept);
  expect(pathsOf(replaced)).toEqual([third.covePath]);

  const reattached = await videoAfterDelivering(second, "a file the upgrade detached");
  expect(reattached).toMatchObject(kept);
  expect(pathsOf(reattached)).toEqual([second.covePath]);

  for (const file of [first, second, third]) {
    const { exitCode } = await isolatedCove.exec(["test", "-f", file.covePath]);
    expect(exitCode, `${file.covePath} is no longer on disk`).toBe(0);
  }
});
