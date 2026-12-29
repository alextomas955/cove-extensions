/**
 * Folds every key requested within one tick into as few fetches as the server answers for. A key is
 * dropped with its last holder, so nothing grows with how far the user scrolled.
 *
 * A rejection from `fetchBatch` resolves every key still waiting to `null`.
 */

export interface FetchedBatch<V> {
  /** A key absent here was not answered, which is not the same as answered with nothing. */
  readonly answers: Map<string, V | null>;
  /**
   * The fetch was given more keys than one page answers for, so the rest are worth asking again.
   */
  readonly moreNotAnswered: boolean;
}

export interface BatchCoalescer<V> {
  /** Returns the release for this holder. */
  request: (key: string) => () => void;
  /** `null` when `key` was fetched with no answer or has not been fetched. */
  get: (key: string) => V | null;
  /** Tells an absent answer from an unfinished read. */
  settled: (key: string) => boolean;
  registered: () => number;
  answered: () => (V | null)[];
  /** Drops the answers held for `keys` and fetches them again. A key with no holder is skipped. */
  reread: (keys: readonly string[]) => void;
  rereadAll: () => void;
}

/**
 * @param fetchBatch answers as many of its keys as one page holds, and says whether it was given
 * more. Its second argument is true only when no key held had an answer as the fetch began
 * @param onChange told when the answers a re-read replaces are dropped, and when a fetch settles
 */
export function createBatchCoalescer<V>(
  fetchBatch: (keys: string[], noAnswersHeld: boolean) => Promise<FetchedBatch<V>>,
  onChange: () => void,
): BatchCoalescer<V> {
  const holders = new Map<string, number>();
  const values = new Map<string, V | null>();
  // A re-read can overlap an earlier fetch of the same key, and the earlier answer can land last.
  const latest = new Map<string, symbol>();
  let queued = new Set<string>();

  function queue(keys: readonly string[]): void {
    if (queued.size === 0) {
      queueMicrotask(() => {
        void flush();
      });
    }
    for (const key of keys) queued.add(key);
  }

  async function flush(): Promise<void> {
    const need = [...queued].filter((key) => !values.has(key));
    queued = new Set();
    if (need.length === 0) return;

    // One fetch at a time, because the server reads each one from Whisparr in sequence.
    let sending = need;
    while (sending.length > 0) {
      const sent = Symbol();
      for (const key of sending) latest.set(key, sent);

      let answered: FetchedBatch<V> | null = null;
      try {
        answered = await fetchBatch(sending, values.size === 0);
      } catch {
        answered = null;
      }

      // A fetch that answered nothing and named no remainder has said all it can.
      const again = new Set(
        answered?.moreNotAnswered === true
          ? sending.filter((key) => latest.get(key) === sent && !answered.answers.has(key))
          : [],
      );

      for (const key of sending) {
        // A key every holder released while the fetch was in flight is not stored, and neither is one
        // asked about again since.
        if (latest.get(key) !== sent || again.has(key)) continue;
        values.set(key, answered?.answers.get(key) ?? null);
      }
      onChange();

      sending = [...again];
    }
  }

  function reread(keys: readonly string[]): void {
    const held = keys.filter((key) => holders.has(key));
    if (held.length === 0) return;

    for (const key of held) {
      values.delete(key);
      latest.delete(key);
    }
    queue(held);

    // Told before the fetch, so a card draws as unsettled and not with an answer that is out of
    // date.
    onChange();
  }

  return {
    request(key) {
      holders.set(key, (holders.get(key) ?? 0) + 1);
      if (!values.has(key)) queue([key]);

      let released = false;
      return () => {
        if (released) return;
        released = true;
        const held = (holders.get(key) ?? 1) - 1;
        if (held > 0) {
          holders.set(key, held);
          return;
        }
        holders.delete(key);
        values.delete(key);
        latest.delete(key);
        queued.delete(key);
      };
    },

    get: (key) => values.get(key) ?? null,
    settled: (key) => values.has(key),
    registered: () => holders.size,
    answered: () => [...values].filter(([key]) => holders.has(key)).map(([, value]) => value),

    reread,

    rereadAll() {
      reread([...holders.keys()]);
    },
  };
}
