/**
 * The count of each state across the cards of one kind on screen.
 *
 * Reads the answers the card badges already fetched rather than asking for anything of its own, so
 * the row costs no request and cannot disagree with the badges beside it.
 *
 * `enabled` gates the count the way it gates a badge's read.
 */
import { useEffect, useState, useSyncExternalStore } from "react";

import type { LibraryCardKind, MetadataSource } from "../wire";
import {
  cardStatusRefusalFor,
  cardStatusSource,
  cardStatusVersion,
  readAnsweredCardStatuses,
  registeredCardCountFor,
  subscribeCardStatus,
  type LibraryPageRefusal,
} from "./cardStatusStore";
import { tallyReadings, type LibraryTally } from "./libraryTallyLogic";

export interface LibraryTallyState {
  readonly tally: LibraryTally;
  /** How many cards of this kind are on the page, answered or not. */
  readonly registered: number;
  /** How many of them the read has answered for. */
  readonly answered: number;
  /** Whether the cards of the page have had the time to mount their badges. */
  readonly settled: boolean;
  /** The source the cards were looked up in, or null before an answer named one. */
  readonly source: MetadataSource | null;
  /** Why the page could not be answered for, or "none" where it was. */
  readonly refusal: LibraryPageRefusal;
}

const NOTHING: LibraryTallyState = {
  tally: tallyReadings([]),
  registered: 0,
  answered: 0,
  settled: false,
  source: null,
  refusal: "none",
};

export function useLibraryTally(kind: LibraryCardKind, enabled: boolean): LibraryTallyState {
  // Subscribed over the version rather than over the answers. A snapshot of the answers is a fresh
  // array on every read, which the subscription cannot compare and so re-renders forever.
  useSyncExternalStore(subscribeCardStatus, cardStatusVersion);

  // A badge registers in its own effect, so a count read as the status turns on is the count of
  // badges that had not mounted yet.
  const [settled, setSettled] = useState(false);
  useEffect(() => {
    const settle = setTimeout(() => {
      setSettled(enabled);
    });
    return () => {
      clearTimeout(settle);
    };
  }, [enabled]);

  if (!enabled) {
    return NOTHING;
  }

  // Counted on each render rather than held between them: a held count can be a page behind what
  // the badges are drawing.
  const answers = readAnsweredCardStatuses(kind);
  return {
    tally: tallyReadings(answers),
    registered: registeredCardCountFor(kind),
    answered: answers.length,
    settled,
    source: cardStatusSource(kind),
    refusal: cardStatusRefusalFor(kind),
  };
}
