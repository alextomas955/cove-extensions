/**
 * What Whisparr has for each card on screen, one record per card kind. Module scope, because each
 * card is its own component instance and they have to fold into one request.
 *
 * Not the query cache: Cove invalidates every query after a selection action and all content
 * queries after almost every job, and each read of the badges asks Whisparr.
 */
import { onCardsChanged, onCardsRunning } from "../common/lib/cardsChanged";
import { isPermissionRefusal } from "../common/lib/wireErrors";
import {
  whisparrSyncGetLibraryStatus,
  type LibraryCardKind,
  type LibraryCardReading,
  type MetadataSource,
} from "../wire";
import {
  createBatchCoalescer,
  type BatchCoalescer,
  type FetchedBatch,
} from "./batchCoalescerLogic";
import type { LibraryPageRefusal } from "./pageReasonLogic";

interface KindRecord {
  readonly cards: BatchCoalescer<LibraryCardReading>;
  readonly running: Set<number>;
  /** The first reason the page's requests established. It outlives the cards it was read for. */
  refusal: LibraryPageRefusal;
  source: MetadataSource | null;
  rows: number;
}

function recordFor(kind: LibraryCardKind): KindRecord {
  return {
    cards: createBatchCoalescer(
      (keys, noAnswersHeld) => readBatch(kind, keys, noAnswersHeld),
      emit,
    ),
    running: new Set(),
    refusal: "none",
    source: null,
    rows: 0,
  };
}

const records: Readonly<Record<LibraryCardKind, KindRecord>> = {
  video: recordFor("video"),
  studio: recordFor("studio"),
  performer: recordFor("performer"),
};

const listeners = new Set<() => void>();

// A snapshot is a fresh object on every read, which a subscription cannot compare, so it would
// render forever.
let version = 0;

function emit(): void {
  version++;
  for (const listener of listeners) listener();
}

export function cardStatusVersion(): number {
  return version;
}

export function subscribeCardStatus(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

// `noAnswersHeld` is true when no card of this kind on screen has an answer yet, and the reason is
// dropped there. While one answered card is on screen the reason belongs to its page.
async function readBatch(
  kind: LibraryCardKind,
  keys: string[],
  noAnswersHeld: boolean,
): Promise<FetchedBatch<LibraryCardReading>> {
  const record = records[kind];
  if (noAnswersHeld) record.refusal = "none";

  // A page can take several requests, and the first reason stands.
  const refuse = (refusal: LibraryPageRefusal): void => {
    if (record.refusal === "none") record.refusal = refusal;
  };

  try {
    const { data: view } = await whisparrSyncGetLibraryStatus({
      path: { kind },
      body: { coveIds: keys.map(Number) },
      throwOnError: true,
    });

    refuse(view.refusal);
    record.source = view.source ?? record.source;

    return {
      answers: new Map(view.rows.map((row) => [String(row.coveId), row.reading])),
      moreNotAnswered: view.moreNotAnswered,
    };
  } catch (error) {
    // Without a reason the user pressed the control and nothing happened.
    refuse(isPermissionRefusal(error) ? "statusNotPermitted" : "statusCouldNotBeRead");
    throw error;
  }
}

/**
 * Both ends emit, because the toolbar control reads the registered count to tell a display mode
 * that mounts no card.
 *
 * @returns the release
 */
export function requestCardStatus(kind: LibraryCardKind, coveId: number): () => void {
  const release = records[kind].cards.request(String(coveId));
  emit();

  return () => {
    release();
    emit();
  };
}

/**
 * A page's reason and the control that reads it again are drawn in the row.
 *
 * @returns the release
 */
export function registerStatusRow(kind: LibraryCardKind): () => void {
  records[kind].rows++;
  emit();

  return () => {
    records[kind].rows--;
    emit();
  };
}

/** The reason is dropped with the answers, because the read that follows establishes its own. */
export function rereadCardStatusPage(kind: LibraryCardKind): void {
  records[kind].refusal = "none";
  records[kind].cards.rereadAll();
}

// Subscribed for the lifetime of the bundle, because a run can start and end while no card is
// mounted.
//
// Only the named cards are read again, except on a page with a reason in force: the reason covers
// every card with no answer, so a read of the named ones alone cannot replace it.
onCardsChanged((kind, coveIds) => {
  if (coveIds === "all") {
    rereadCardStatusPage(kind);
    return;
  }
  const { cards, refusal } = records[kind];
  const keys = coveIds.map(String);
  if (refusal !== "none" && keys.some((key) => cards.settled(key))) {
    rereadCardStatusPage(kind);
  } else {
    cards.reread(keys);
  }
});

onCardsRunning((kind, coveIds, isRunning) => {
  const { running } = records[kind];
  for (const coveId of coveIds) {
    if (isRunning) {
      running.add(coveId);
    } else {
      running.delete(coveId);
    }
  }
  emit();
});

export interface CardStatus {
  /** Null where nothing was established for this card. */
  readonly reading: LibraryCardReading | null;
  /** False while the read is still in flight. */
  readonly settled: boolean;
  readonly running: boolean;
  /**
   * A card with no reading means "not linked" on a page that was answered, and nothing on one that
   * was not.
   */
  readonly pageRefused: boolean;
  /**
   * Whether the card keeps an empty line, so it does not change height when an answer arrives. A
   * failed read can only be read again from the row, so a card on a page with no row, such as
   * Cove's home page, gives the line up.
   */
  readonly keepsLine: boolean;
  /** Null before an answer named one. */
  readonly source: MetadataSource | null;
}

export function cardStatusOf(kind: LibraryCardKind, coveId: number): CardStatus {
  const { cards, running, refusal, source, rows } = records[kind];
  const settled = cards.settled(String(coveId));
  return {
    reading: cards.get(String(coveId)),
    settled,
    running: running.has(coveId),
    pageRefused: refusal !== "none",
    keepsLine:
      !settled ||
      (rows > 0 && refusal !== "noInstanceConnected" && refusal !== "statusNotPermitted"),
    source,
  };
}

export interface PageStatus {
  /** For every answered card still on screen. Null is a card the read answered nothing for. */
  readonly answers: readonly (LibraryCardReading | null)[];
  /** Answered or not. */
  readonly registered: number;
  /** Null before an answer named one. */
  readonly source: MetadataSource | null;
  readonly refusal: LibraryPageRefusal;
}

export function pageStatusOf(kind: LibraryCardKind): PageStatus {
  const { cards, source, refusal } = records[kind];
  return { answers: cards.answered(), registered: cards.registered(), source, refusal };
}
