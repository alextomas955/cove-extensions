/** Reads the answers the card badges already fetched, so the row costs no request. */
import { useEffect, useState, useSyncExternalStore } from "react";

import type { LibraryCardKind } from "../wire";
import {
  cardStatusVersion,
  pageStatusOf,
  subscribeCardStatus,
  type PageStatus,
} from "./cardStatusStore";
import { tallyReadings, type LibraryTally } from "./libraryTallyLogic";
import { useLibraryStatusOn } from "./libraryToggleStore";

export interface LibraryTallyState extends Omit<PageStatus, "answers"> {
  readonly tally: LibraryTally;
  readonly answered: number;
  /** Whether the cards of the page have had the time to mount their badges. */
  readonly settled: boolean;
}

export function useLibraryTally(kind: LibraryCardKind): LibraryTallyState {
  useSyncExternalStore(subscribeCardStatus, cardStatusVersion);

  // A badge registers in its own effect, so a count read as the status turns on misses badges that
  // had not mounted yet.
  const on = useLibraryStatusOn();
  const [settled, setSettled] = useState(false);
  useEffect(() => {
    const settle = setTimeout(() => {
      setSettled(on);
    });
    return () => {
      clearTimeout(settle);
    };
  }, [on]);

  // Counted on each render, because a held count can be a page behind the badges.
  const { answers, ...page } = pageStatusOf(kind);
  return { ...page, tally: tallyReadings(answers), answered: answers.length, settled };
}
