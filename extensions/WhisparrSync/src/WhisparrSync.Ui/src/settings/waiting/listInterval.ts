export const LIST_INTERVAL_MS = 10_000;

/**
 * For a list on the page, which changes while the page is open. A list that was never read is read again
 * only on a press, because each read takes its "Try again" away.
 */
export function listInterval({ state }: { state: { data: unknown } }): number | false {
  return state.data === undefined ? false : LIST_INTERVAL_MS;
}
