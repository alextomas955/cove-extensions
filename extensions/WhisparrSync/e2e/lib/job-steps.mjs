// This extension's jobs: starting one, and following one to its end.
import { expect } from "@cove-extensions/e2e";
import { attemptUntil } from "@cove-extensions/e2e/poll";

import { extensionRoute } from "./contract.mjs";

const JOB_BUDGET_MS = 120_000;
const LIBRARY_RUN_BUDGET_MS = 240_000;
const SETTLED_JOB_STATES = ["completed", "failed", "cancelled"];

/**
 * Follows one enqueued run through the extension's own status route until it settles, and insists
 * it ended as `ends` names: "completed", "failed" or "cancelled".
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

/** Starts Link my files on one studio and follows it to a completed state. */
export async function linkMyFiles(api, studio, label) {
  const started = await api.post(extensionRoute(`entity/studio/${String(studio.id)}/link-files`));
  expect(
    started.json?.refusal ?? "absent",
    `${label} refused before it started: ${String(started.text).slice(0, 300)}`,
  ).toBe("none");
  return await followJob(api, started.json.jobId, label);
}

/** Starts the library run over the whole library and follows it to a completed state. */
export async function runLibrary(api, label) {
  const started = await api.post(extensionRoute("sync/run"), { alsoMonitor: false });
  expect(
    started.json?.refusal ?? "none",
    `${label} refused before it started: ${String(started.text).slice(0, 300)}`,
  ).toBe("none");
  return await followJob(api, started.json?.jobId, label, { timeoutMs: LIBRARY_RUN_BUDGET_MS });
}
