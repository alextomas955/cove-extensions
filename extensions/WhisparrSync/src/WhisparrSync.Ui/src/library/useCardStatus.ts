/** One card's status data layer: the only place a card badge reads what the instance holds. */
import { useEffect, useSyncExternalStore } from "react";

import type { LibraryCardKind } from "../wire";
import {
  cardStatusOf,
  cardStatusVersion,
  requestCardStatus,
  subscribeCardStatus,
  type CardStatus,
} from "./cardStatusStore";

export function useCardStatus(kind: LibraryCardKind, coveId: number): CardStatus {
  useSyncExternalStore(subscribeCardStatus, cardStatusVersion);
  useEffect(() => requestCardStatus(kind, coveId), [kind, coveId]);
  return cardStatusOf(kind, coveId);
}
