// Every claim is read back from Cove. The callback answers the same for a delivery that imported
// nothing, so its status proves only that the delivery was accepted.
//
// Whisparr runs here because a delivery names no root folder, and the extension reads the roots
// from the instance that reported it.
import { expect } from "@cove-extensions/e2e";

import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { CALLBACK_ROUTE } from "../../lib/contract.mjs";
import { pathsOf, videoDetail, videosIn } from "../../lib/cove-videos.mjs";
import {
  callbackSecret,
  deliver,
  deliveredRemoteId,
  deliveryNaming,
  placeForDelivery,
  whisparrCaller,
} from "../../lib/delivery-steps.mjs";
import { STASHDB_STUB_SERVER } from "../../lib/provider-stub.mjs";
import { whisparrEntity } from "../../lib/whisparr-instance.mjs";

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// A delivery is inbound, so the setup check gates nothing here, and the library has to start empty.
test.use({ setupReady: false, stashdbStub: true });

test(
  "a delivery is refused without the secret, and with it registers the file under the identity it named",
  { tag: "@smoke" },
  async ({ isolatedCove, connected }) => {
    const { api } = connected;
    const file = await placeForDelivery(isolatedCove);
    const body = deliveryNaming({ path: file.reportedPath, size: file.size });

    const refused = await whisparrCaller(() => isolatedCove.baseUrl).post(CALLBACK_ROUTE, body);
    expect(refused.status, "a delivery with no secret was not refused").toBe(401);
    expect(await videosIn(api), "a refused delivery registered a video").toEqual([]);

    const delivered = await deliver(
      whisparrCaller(() => isolatedCove.baseUrl, { secret: await callbackSecret(api) }),
      body,
      "the callback refused a delivery with the secret",
    );
    // The caller is anonymous, so an answer that named the file would let it probe the disk.
    expect(delivered.text).not.toContain(file.tail);

    const registered = await videosIn(api);
    expect(registered, "the delivery did not register exactly one video").toHaveLength(1);

    const held = await videoDetail(api, registered[0].id);
    expect(pathsOf(held)).toEqual([file.covePath]);
    expect(held.remoteIds).toEqual([
      { endpoint: STASHDB_STUB_SERVER.endpoint, remoteId: deliveredRemoteId() },
    ]);
  },
);

test("a delivery lists its scene's performers in Whisparr, and leaves them unmonitored", async ({
  isolatedCove,
  connected,
}) => {
  const { api, instance, remoteId, studioName, whisparr } = connected;
  const performer = { foreignId: "cove-e2e-imported-performer", name: "Imported Performer" };
  await whisparr.seedEntity({
    kind: "performer",
    foreignId: performer.foreignId,
    title: performer.name,
    visibility: "hidden",
  });
  await whisparr.seedScenes({
    studioForeignId: remoteId,
    studioTitle: studioName,
    scenes: [{ foreignId: deliveredRemoteId(), title: "Imported", performers: [performer] }],
  });
  expect(await whisparrEntity(instance, "performer", performer.foreignId)).toMatchObject({
    visibility: "hidden",
  });

  const file = await placeForDelivery(isolatedCove);
  await deliver(
    whisparrCaller(() => isolatedCove.baseUrl, { secret: await callbackSecret(api) }),
    deliveryNaming({ path: file.reportedPath, size: file.size }),
    "the callback refused a delivery with the secret",
  );

  await expect
    .poll(() => whisparrEntity(instance, "performer", performer.foreignId), { timeout: 90_000 })
    .toMatchObject({ visibility: "visible", monitored: false });
});
