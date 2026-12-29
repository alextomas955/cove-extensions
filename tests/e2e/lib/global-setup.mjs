// Creates one network per parallel slot, which the harness stacks of that slot join. It runs before
// any browser starts, because a new network adds a host address and Chromium then drops its
// requests.
//
// The fixtures reach each other by fixed names, such as `stashdb.org` for the metadata stub, so two
// workers cannot share a network.
//
// This process stays connected to Testcontainers' reaper for the whole run. The reaper removes the
// networks when the last connected run on this Docker has ended or was killed.
import { execFile } from "node:child_process";
import { createHash } from "node:crypto";
import { join } from "node:path";
import { promisify } from "node:util";
import {
  getContainerRuntimeClient,
  getReaper,
  LABEL_TESTCONTAINERS_SESSION_ID,
} from "testcontainers";

const run = promisify(execFile);

// Two checkouts can run at once, so each has networks of its own. Lower-cased because a worker can
// load this file under a drive letter spelled in the other case.
const CHECKOUT = createHash("sha256")
  .update(join(import.meta.dirname, "..", "..", "..").toLowerCase())
  .digest("hex")
  .slice(0, 8);

const NETWORK_BASE = process.env.COVE_E2E_NETWORK || `cove-e2e-${CHECKOUT}`;

/**
 * `TEST_PARALLEL_INDEX` stays below the worker count. `TEST_WORKER_INDEX` grows when a worker
 * restarts, and would name a network that setup never created.
 */
export function networkForSlot(slot = process.env.TEST_PARALLEL_INDEX ?? "0") {
  return `${NETWORK_BASE}-${slot}`;
}

export default async function globalSetup(config) {
  const slots = Math.max(1, config?.workers ?? 1);
  const { sessionId } = await getReaper(await getContainerRuntimeClient());
  const session = `${LABEL_TESTCONTAINERS_SESSION_ID}=${sessionId}`;

  for (let slot = 0; slot < slots; slot++) {
    const network = networkForSlot(String(slot));
    // Runs at the same time share the session. A network of another session has lost its reaper and
    // would stay forever, so it is made again.
    const { stdout: ofThisSession } = await run("docker", [
      "network",
      "ls",
      "-q",
      "--filter",
      `name=^${network}$`,
      "--filter",
      `label=${session}`,
    ]);
    if (!ofThisSession.trim()) await run("docker", ["network", "rm", network]).catch(() => {});
    try {
      await run("docker", [
        "network",
        "create",
        "--label",
        "com.cove-extensions.e2e=shared-harness-network",
        "--label",
        session,
        network,
      ]);
      console.log(`[e2e] created docker network '${network}'`);
    } catch (error) {
      // The CLI exits 1 for every failure, so only its message separates an existing network from a
      // daemon that is not running.
      const detail = String(error.stderr ?? error.message).trim();
      if (!/already exists/i.test(detail)) {
        throw new Error(`Could not create the shared e2e network '${network}': ${detail}`, {
          cause: error,
        });
      }
    }
  }
}
