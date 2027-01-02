import { expect } from "@cove-extensions/e2e";
import { hostJobEnd, hostJobs } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { EXTENSION_ID, extensionRoute } from "./contract.mjs";
import { recordedPaths } from "./whisparr-instance.mjs";

const JOB_BUDGET_MS = 120_000;
const LIBRARY_RUN_BUDGET_MS = 240_000;
const SETTLED_JOB_STATES = ["completed", "failed", "cancelled"];

/** Follows one run until it ends. Fails unless it ended as `ends` names. */
export async function followJob(
  api,
  jobId,
  label,
  { ends = "completed", timeoutMs = JOB_BUDGET_MS } = {},
) {
  const job = await hostJobEnd(api, jobId, { timeoutMs });
  expect(job.status, `${label} ended otherwise: ${JSON.stringify(job)}`).toBe(ends);
  return job;
}

export async function syncMyScenes(api, studio, label) {
  const started = await api.post(extensionRoute(`entity/studio/${String(studio.id)}/sync-scenes`));
  expect(
    started.json?.refusal?.kind ?? "absent",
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

/**
 * Runs `act`, waits for each job of the extension's type `name` that it starts, and answers what each
 * said, the newest first. Another change during a run starts another one, which can have nothing left to do.
 */
async function jobsAfter(api, name, label, act) {
  const jobsIn = async () =>
    (await hostJobs(api)).filter((job) => job.type === `ext:${EXTENSION_ID}:${name}`);
  const earlier = new Set((await jobsIn()).map((job) => job.id));
  await act();
  const started = await pollUntil(
    async () => (await jobsIn()).filter((job) => !earlier.has(job.id)),
    (jobs) => jobs.length > 0 && jobs.every((job) => SETTLED_JOB_STATES.includes(job.status)),
    { timeoutMs: JOB_BUDGET_MS, intervalMs: 1_000, label },
  );
  const ended = await Promise.all(started.map((job) => followJob(api, job.id, label)));
  return ended.map((job) => job.summary);
}

/**
 * Waits until the instance records exactly these files for the entry. An import that it accepted runs after
 * the job that asked for it.
 */
export async function expectRecorded(instance, entryId, paths, message) {
  await expect
    .poll(() => recordedPaths(instance, entryId), { message, timeout: JOB_BUDGET_MS })
    .toEqual(paths);
}

/** As `jobsAfter`, for the job that tells Whisparr of a file with another place, name or scene. */
export const filesUpdatedAfter = (api, label, act) =>
  jobsAfter(api, "move-files-to-new-scenes", `the job after ${label}`, act);

export const cleanUpAfter = (api, label, act) =>
  jobsAfter(api, "clean-up-deleted-files", `the clean-up after ${label}`, act);
