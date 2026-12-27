// Renamer's jobs, followed through the route the panel uses, not the host's own job route. Cove gates
// `GET /api/jobs/{id}` on unrestricted read, so an owner polling it would see the job finish while the
// extension's own `job-status/{jobId}`, which the panel reads, went unexercised.
import { expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { ROUTE } from "./renamer-fixtures.mjs";

const TERMINAL = new Set(["completed", "failed", "cancelled"]);

/** Follows one enqueued job to its end, and insists that it completed. */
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

/** Renames the videos in one request, and returns once the job has completed. */
export async function renameVideos(api, ids) {
  const enqueued = await api.post(`${ROUTE}/renamer`, { EntityType: "video", EntityIds: ids });
  expect(enqueued.status, `the rename answered ${enqueued.status}: ${enqueued.text}`).toBe(202);
  await followJob(api, enqueued.json.jobId);
}
