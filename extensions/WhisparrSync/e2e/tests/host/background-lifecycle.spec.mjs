// The host starts the extension's background worker, and disabling the extension cancels it.
//
// Cove cancels the worker's token and then blocks on the worker's task, so a worker that ignores the
// token hangs shutdown, disable and rebuild. The disable below carries its own bound, so that hang is
// reported as one.
import { test as base, expect, createApiClient } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { DISABLE_ROUTE, ENABLE_ROUTE, HOST_CONFIGURATION_ROUTE } from "../../lib/contract.mjs";
import { isolatedCoveFixture } from "../../lib/whisparr-sync-fixtures.mjs";

const STOP_BUDGET_MS = 20_000;

// A re-enable republishes the endpoints a moment after the request that asked for it returns.
const PROBE_BUDGET_MS = 60_000;

const test = base.extend({
  isolatedHarness: isolatedCoveFixture(),
});

/** The probe's answer once `predicate` holds for it. */
async function probeUntil(api, predicate, label) {
  const answered = await pollUntil(
    () => api.get(HOST_CONFIGURATION_ROUTE),
    (probe) => probe.status === 200 && predicate(probe.json ?? {}),
    { timeoutMs: PROBE_BUDGET_MS, intervalMs: 500, label },
  );
  return answered.json;
}

// `@smoke` - part of the selection host-configuration.spec.mjs explains.
test(
  "the host starts the worker, and disabling the extension cancels it without hanging the stop",
  { tag: "@smoke" },
  async ({ isolatedHarness }) => {
    const api = createApiClient(
      () => isolatedHarness.baseUrl,
      () => isolatedHarness.token,
    );

    const started = await probeUntil(
      api,
      (view) => Boolean(view.workerStartedAtUtc),
      "the host to start the extension's background worker",
    );
    expect(
      started.workerCancelledAtUtc,
      "the worker reported a cancellation before anything cancelled it",
    ).toBeNull();

    const disabled = await api
      .post(DISABLE_ROUTE, undefined, { signal: AbortSignal.timeout(STOP_BUDGET_MS) })
      .catch((cause) => {
        if (cause?.name !== "TimeoutError") throw cause;
        throw new Error(
          `POST ${DISABLE_ROUTE} did not answer within ${STOP_BUDGET_MS}ms. Cove blocks on the ` +
            "worker's task while stopping it, so a worker whose awaits do not take its cancellation " +
            "token hangs here.",
          { cause },
        );
      });
    expect(disabled.status, `POST ${DISABLE_ROUTE} answered: ${disabled.text}`).toBe(200);

    const enabled = await api.post(ENABLE_ROUTE);
    expect(enabled.status, `POST ${ENABLE_ROUTE} answered: ${enabled.text}`).toBe(200);

    const afterStop = await probeUntil(
      api,
      (view) => Boolean(view.workerCancelledAtUtc),
      "the extension to report its worker as cancelled",
    );
    expect(Date.parse(afterStop.workerCancelledAtUtc)).toBeGreaterThanOrEqual(
      Date.parse(started.workerStartedAtUtc),
    );
  },
);
