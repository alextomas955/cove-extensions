// Creates the networks the harness stacks join (see docker/docker-compose.yml). It runs before any
// worker because creating a network raises a host address event, and no browser exists yet.
//
// One network per parallel slot. The fixtures reach each other by fixed names, such as `stashdb.org`
// for the metadata stub, so on a network two workers shared one could reach the other's container.
//
// The networks are left in place, and the next run joins them.
import { execFile } from "node:child_process";
import { createHash } from "node:crypto";
import { join } from "node:path";
import { promisify } from "node:util";

const run = promisify(execFile);

// Two checkouts can run at once, so each has networks of its own. Lower-cased because a worker can
// load this file under a drive letter spelled in the other case.
const CHECKOUT = createHash("sha256")
  .update(join(import.meta.dirname, "..", "..", "..").toLowerCase())
  .digest("hex")
  .slice(0, 8);

/** The base name; each slot appends its own index. */
const NETWORK_BASE = process.env.COVE_E2E_NETWORK || `cove-e2e-${CHECKOUT}`;

/**
 * The network for one parallel slot.
 *
 * Keyed on Playwright's `TEST_PARALLEL_INDEX`, which is bounded by the worker count and reused when
 * a worker restarts. `TEST_WORKER_INDEX` grows and would name a network that setup never created.
 */
export function networkForSlot(slot = process.env.TEST_PARALLEL_INDEX ?? "0") {
  return `${NETWORK_BASE}-${slot}`;
}

export default async function globalSetup(config) {
  const slots = Math.max(1, config?.workers ?? 1);

  for (let slot = 0; slot < slots; slot++) {
    const network = networkForSlot(String(slot));
    try {
      await run("docker", [
        "network",
        "create",
        "--label",
        "com.cove-extensions.e2e=shared-harness-network",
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
