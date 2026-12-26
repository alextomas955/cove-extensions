/**
 * The count of each state across the cards of one kind on screen.
 *
 * Reads the answers the card badges already fetched rather than asking for anything of its own, so
 * the row costs no request and cannot disagree with the badges beside it.
 */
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
  /** How many of the registered cards the read has answered for. */
  readonly answered: number;
  /** Whether the cards of the page have had the time to mount their badges. */
  readonly settled: boolean;
}

export function useLibraryTally(kind: LibraryCardKind): LibraryTallyState {
  useSyncExternalStore(subscribeCardStatus, cardStatusVersion);

  // A badge registers in its own effect, so a count read as the status turns on is the count of
  // badges that had not mounted yet.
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

  // Counted on each render rather than held between them: a held count can be a page behind what
  // the badges are drawing.
  const { answers, ...page } = pageStatusOf(kind);
  return { ...page, tally: tallyReadings(answers), answered: answers.length, settled };
}
