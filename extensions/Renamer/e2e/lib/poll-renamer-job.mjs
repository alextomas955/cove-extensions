// Waits on a Renamer run through `job-status/{jobId}`, the route the panel reads. Polling the host's
// own `GET /api/jobs/{id}` would leave that route unexercised.
//
// A failed or cancelled run is terminal too, so every caller asserts the status it needs.
import { pollUntil } from "@cove-extensions/e2e/poll";

const TERMINAL = new Set(["completed", "failed", "cancelled"]);

/**
 * Polls `GET {routeBase}/job-status/{jobId}` until the run reaches a terminal state.
 *
 * @param {object} api - the request helper, driven as whichever principal the spec is testing.
 * @param {string} routeBase - the extension's route prefix, e.g. `/api/extensions/<id>`.
 * @param {string} jobId - the id the enqueue returned.
 * @returns the last status body, whose `status` is one of {@link TERMINAL}.
 */
export async function pollRenamerJob(api, routeBase, jobId, { timeoutMs = 60_000 } = {}) {
  return pollUntil(
    () => api.get(`${routeBase}/job-status/${jobId}`).then((r) => r.json),
    (job) => TERMINAL.has(job?.status?.toLowerCase()),
    { timeoutMs, label: `renamer job ${jobId} to finish` },
  );
}
