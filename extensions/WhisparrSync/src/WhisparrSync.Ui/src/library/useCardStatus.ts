/** One card's status data layer: the only place a card badge reads what the instance holds. */
import { useEffect, useSyncExternalStore } from "react";

import type { LibraryCardKind } from "../wire";
import {
  cardStatusOf,
  requestCardStatus,
  subscribeCardStatus,
  type CardStatus,
} from "./cardStatusStore";

export function useCardStatus(kind: LibraryCardKind, coveId: number): CardStatus {
  // The store tells every card of every change. Compared as text, because the facts are a new object
  // on each read, so a card is drawn again only when its own facts change.
  useSyncExternalStore(subscribeCardStatus, () => JSON.stringify(cardStatusOf(kind, coveId)));
  useEffect(() => requestCardStatus(kind, coveId), [kind, coveId]);
  return cardStatusOf(kind, coveId);
}
