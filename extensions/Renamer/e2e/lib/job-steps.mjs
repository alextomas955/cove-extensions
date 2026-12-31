import { expect } from "@cove-extensions/e2e";
import { hostJobEnd } from "@cove-extensions/e2e/cove-api";

import { ROUTE } from "./renamer-fixtures.mjs";

export async function followJob(api, jobId, options) {
  const job = await hostJobEnd(api, jobId, options);
  expect(job.status, `renamer job ${jobId} ended otherwise: ${JSON.stringify(job)}`).toBe(
    "completed",
  );
}

export async function renameVideos(api, ids) {
  const enqueued = await api.post(`${ROUTE}/renamer`, { EntityType: "video", EntityIds: ids });
  expect(enqueued.status, `the rename answered ${enqueued.status}: ${enqueued.text}`).toBe(202);
  await followJob(api, enqueued.json.jobId);
}
