// The host starts the extension's background worker, and disabling the extension cancels it.
//
// Only the worker starts the scan that follows an import, so that scan shows that the worker runs.
//
// Cove cancels the worker's token and then blocks on the worker's task, so a worker that ignores the
// token hangs shutdown, disable and rebuild. The disable below carries its own bound, so that hang is
// reported as one.
import { expect } from "@cove-extensions/e2e";
import { hostJobs } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { CALLBACK_STATUS_ROUTE, DISABLE_ROUTE, ENABLE_ROUTE } from "../../lib/contract.mjs";
import {
  callbackSecret,
  deliver,
  deliveryNaming,
  placeForDelivery,
  whisparrCaller,
} from "../../lib/delivery-steps.mjs";

const STOP_BUDGET_MS = 20_000;

// A re-enable republishes the endpoints a moment after the request that asked for it returns.
const ROUTES_BUDGET_MS = 60_000;

const SCAN_BUDGET_MS = 90_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({ setupReady: false, stashdbStub: true });

const scans = async (api) => (await hostJobs(api)).filter((job) => job.type === "scan").length;

/** Delivers one new file and waits for the scan that the worker starts over it. */
async function workerScansANewFile(api, isolatedCove, label) {
  const before = await scans(api);
  const file = await placeForDelivery(isolatedCove);
  await deliver(
    whisparrCaller(() => isolatedCove.baseUrl, { secret: await callbackSecret(api) }),
    deliveryNaming({ path: file.reportedPath, size: file.size }),
    "the callback refused a delivery with the secret",
  );
  await expect.poll(() => scans(api), { timeout: SCAN_BUDGET_MS, message: label }).toBe(before + 1);
}

// `@smoke` - part of the selection permissions.spec.mjs explains.
test(
  "the host starts the worker, and disabling the extension cancels it without hanging the stop",
  { tag: "@smoke" },
  async ({ isolatedCove, connected }) => {
    const { api } = connected;
    // The install started the worker in a running Cove, and only a restart makes the host start it.
    await isolatedCove.restart();
    await workerScansANewFile(api, isolatedCove, "the worker did not run before the stop");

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
    await pollUntil(
      () => api.get(CALLBACK_STATUS_ROUTE),
      (answered) => answered.status === 200,
      { timeoutMs: ROUTES_BUDGET_MS, intervalMs: 500, label: "the enabled extension to answer" },
    );

    await workerScansANewFile(api, isolatedCove, "the worker did not run again after the enable");
  },
);
