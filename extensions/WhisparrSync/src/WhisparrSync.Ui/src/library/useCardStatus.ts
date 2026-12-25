/**
 * One card's status data layer: the only place a card badge reads what the instance holds.
 *
 * `enabled` gates the subscription, the snapshot and the registration together. With it off nothing
 * is registered and no request is sent at all.
 */
import { useCallback, useEffect, useSyncExternalStore } from "react";

import type { LibraryCardKind, LibraryCardReading, MetadataSource } from "../wire";
import {
  cardIsRunning,
  cardKeepsItsLine,
  cardStatusRefusalFor,
  cardStatusSettled,
  cardStatusSource,
  readCardStatus,
  requestCardStatus,
  subscribeCardStatus,
} from "./cardStatusStore";

export interface CardStatus {
  /** What the instance holds, or null where nothing was established for this card. */
  readonly reading: LibraryCardReading | null;
  /** Whether the read has answered. False while it is still in flight. */
  readonly settled: boolean;
  /** Whether a run this browser started is still working through this card. */
  readonly running: boolean;
  /**
   * Whether the page could not be answered for at all.
   *
   * A card with no reading means two different things. Where the page was answered, the library
   * holds no id the instance could be asked by. Where it was refused, nothing was established about
   * any card, and the reason is stated once for the page rather than on every card.
   */
  readonly pageRefused: boolean;
  /** Whether the card keeps its badge's line while it has nothing to draw there. */
  readonly keepsLine: boolean;
  /** The source the card was looked up in, or null before an answer named one. */
  readonly source: MetadataSource | null;
}

export function useCardStatus(kind: LibraryCardKind, coveId: number, enabled: boolean): CardStatus {
  const subscribe = useCallback(
    (onChange: () => void) => (enabled ? subscribeCardStatus(onChange) : () => undefined),
    [enabled],
  );

  const reading = useSyncExternalStore(subscribe, () =>
    enabled ? readCardStatus(kind, coveId) : null,
  );
  const settled = useSyncExternalStore(subscribe, () =>
    enabled ? cardStatusSettled(kind, coveId) : false,
  );

  const running = useSyncExternalStore(subscribe, () =>
    enabled ? cardIsRunning(kind, coveId) : false,
  );

  const pageRefused = useSyncExternalStore(subscribe, () =>
    enabled ? cardStatusRefusalFor(kind) !== "none" : false,
  );

  const keepsLine = useSyncExternalStore(subscribe, () =>
    enabled ? cardKeepsItsLine(kind, coveId) : false,
  );

  const source = useSyncExternalStore(subscribe, () => (enabled ? cardStatusSource(kind) : null));

  useEffect(() => {
    if (!enabled) return undefined;
    return requestCardStatus(kind, coveId);
  }, [enabled, kind, coveId]);

  return { reading, settled, running, pageRefused, keepsLine, source };
}
