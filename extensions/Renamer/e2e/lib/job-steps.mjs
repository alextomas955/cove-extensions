// Reads the extension's own job-status route, as the panel does. Cove's own job route needs another
// permission.
import { expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { ROUTE } from "./renamer-fixtures.mjs";

const TERMINAL = new Set(["completed", "failed", "cancelled"]);

export async function followJob(api, jobId, { timeoutMs = 60_000 } = {}) {
  const job = await pollUntil(
    () => api.get(`${ROUTE}/job-status/${jobId}`).then((r) => r.json),
    (status) => TERMINAL.has(status?.status),
    { timeoutMs, label: `renamer job ${jobId} to finish` },
  );
  expect(job.status, `renamer job ${jobId} ended otherwise: ${JSON.stringify(job)}`).toBe(
    "completed",
  );
}

export async function renameVideos(api, ids) {
  const enqueued = await api.post(`${ROUTE}/renamer`, { EntityType: "video", EntityIds: ids });
  expect(enqueued.status, `the rename answered ${enqueued.status}: ${enqueued.text}`).toBe(202);
  await followJob(api, enqueued.json.jobId);
}
