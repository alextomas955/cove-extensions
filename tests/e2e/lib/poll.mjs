// The one retry loop in this harness. Some writes, such as the end of a job, are not visible to the
// next request.

/**
 * Runs `attempt` until it returns `{ value }` or the deadline passes. Anything falsy is retried.
 *
 * The deadline is checked only between attempts, so `attemptTimeoutMs` bounds one attempt through
 * its signal. Docker's port proxy accepts a connection while the app behind it still starts, and
 * such a call can stay open.
 *
 * A timeout is returned and not thrown, so that each caller names its own operation. `note` holds
 * what the last attempt recorded about itself.
 *
 * @param {(signal: AbortSignal|undefined, note: (text: string) => void) => Promise<{value: unknown}|null|undefined>} attempt
 * @param {{timeoutMs: number, intervalMs: number, attemptTimeoutMs?: number, label: string}} options
 */
export async function attemptUntil(
  attempt,
  { timeoutMs, intervalMs, attemptTimeoutMs, label = "attemptUntil" },
) {
  if (!Number.isFinite(timeoutMs) || timeoutMs <= 0) {
    throw new TypeError(`${label}: timeoutMs must be a positive number, got ${timeoutMs}`);
  }
  const deadline = Date.now() + timeoutMs;
  let note = "never attempted";
  const record = (text) => {
    note = text;
  };
  for (;;) {
    const signal =
      attemptTimeoutMs === undefined ? undefined : AbortSignal.timeout(attemptTimeoutMs);
    const settled = await attempt(signal, record);
    if (settled) return { settled: true, value: settled.value, note };
    if (Date.now() + intervalMs >= deadline) return { settled: false, note };
    await new Promise((r) => setTimeout(r, intervalMs));
  }
}

/** Calls `fn` until `predicate` accepts its result, then returns that result. */
export async function pollUntil(
  fn,
  predicate,
  { timeoutMs = 30_000, intervalMs = 300, label = "condition" } = {},
) {
  const { settled, value, note } = await attemptUntil(
    async (_signal, note) => {
      const last = await fn();
      note(JSON.stringify(last));
      return predicate(last) ? { value: last } : null;
    },
    { timeoutMs, intervalMs, label: "pollUntil" },
  );
  if (!settled) {
    throw new Error(`pollUntil: "${label}" was not met within ${timeoutMs}ms. Last value: ${note}`);
  }
  return value;
}
