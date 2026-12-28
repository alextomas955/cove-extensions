import { expect } from "@cove-extensions/e2e";
import { hostJobs } from "@cove-extensions/e2e/cove-api";
import { attemptUntil, pollUntil } from "@cove-extensions/e2e/poll";

import { EXTENSION_ID, extensionRoute } from "./contract.mjs";

const JOB_BUDGET_MS = 120_000;
const LIBRARY_RUN_BUDGET_MS = 240_000;
const SETTLED_JOB_STATES = ["completed", "failed", "cancelled"];

/**
 * Follows one run through the extension's own status route until it ends. Fails unless it ended as
 * `ends` names: "completed", "failed" or "cancelled".
 */
export async function followJob(
  api,
  jobId,
  label,
  { ends = "completed", timeoutMs = JOB_BUDGET_MS } = {},
) {
  const { settled, value, note } = await attemptUntil(
    async (_signal, record) => {
      const status = await api.get(extensionRoute(`job-status/${String(jobId)}`));
      record(`${String(status.status)} with state ${String(status.json?.status ?? "absent")}`);
      return SETTLED_JOB_STATES.includes(status.json?.status) ? { value: status.json } : null;
    },
    { timeoutMs, intervalMs: 1_000, label },
  );
  expect(
    settled,
    `${label} never settled within ${String(timeoutMs)}ms; its status route last answered ${note}`,
  ).toBe(true);
  expect(value.status, `${label} ended otherwise: ${JSON.stringify(value)}`).toBe(ends);
  return value;
}

export async function linkMyFiles(api, studio, label) {
  const started = await api.post(extensionRoute(`entity/studio/${String(studio.id)}/link-files`));
  expect(
    started.json?.refusal ?? "absent",
    `${label} refused before it started: ${String(started.text).slice(0, 300)}`,
  ).toBe("none");
  return await followJob(api, started.json.jobId, label);
}

export async function runLibrary(api, label) {
  const started = await api.post(extensionRoute("sync/run"), { alsoMonitor: false });
  expect(
    started.json?.refusal ?? "none",
    `${label} refused before it started: ${String(started.text).slice(0, 300)}`,
  ).toBe("none");
  return await followJob(api, started.json?.jobId, label, { timeoutMs: LIBRARY_RUN_BUDGET_MS });
}

const cleanUpsIn = async (api) =>
  (await hostJobs(api)).filter((job) => job.type === `ext:${EXTENSION_ID}:clean-up-deleted-files`);

/**
 * Runs `act`, waits for the clean-up it starts, and answers what each run said. A delete during a
 * run starts another one.
 */
export async function cleanUpAfter(api, label, act) {
  const earlier = new Set((await cleanUpsIn(api)).map((job) => job.id));
  await act();
  const started = await pollUntil(
    async () => (await cleanUpsIn(api)).filter((job) => !earlier.has(job.id)),
    (jobs) => jobs.length > 0 && jobs.every((job) => SETTLED_JOB_STATES.includes(job.status)),
    { timeoutMs: JOB_BUDGET_MS, intervalMs: 1_000, label: `the clean-up after ${label}` },
  );
  const ended = await Promise.all(
    started.map((job) => followJob(api, job.id, `the clean-up after ${label}`)),
  );
  return ended.map((job) => job.summary);
}
