// Whisparr's own command list, read once Whisparr has nothing left to run.
import { pollUntil } from "@cove-extensions/e2e/poll";

import { instanceRead } from "./whisparr-instance.mjs";

const UNFINISHED = new Set(["queued", "started"]);
const IDLE_BUDGET_MS = 60_000;

/**
 * The names of every command Whisparr lists, once none is queued or running. A finished command can
 * no longer start another, so a name absent then was never asked for.
 */
export async function commandNamesWhenIdle(instance) {
  const commands = await pollUntil(
    () => instanceRead(instance, "/api/v5/command", "roster", Array.isArray),
    (listed) => !listed.some((command) => UNFINISHED.has(command.status)),
    { timeoutMs: IDLE_BUDGET_MS, intervalMs: 500, label: "Whisparr to finish its commands" },
  );
  return commands.map((command) => command.name);
}
