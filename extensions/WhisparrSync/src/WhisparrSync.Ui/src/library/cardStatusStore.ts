/**
 * What the connected instance holds for each card on screen, one record per card kind.
 *
 * Module scope because each card renders its own component instance and they have to fold into one
 * request. One coalescer per kind, so one entity's answer cannot paint onto another kind's card
 * with the same number.
 *
 * Not the query cache: Cove invalidates every query after a selection action and all content
 * queries after almost every job, which would read every badge again, and each read asks Whisparr.
 * The page's facts, such as its reason and its row count, belong to no card's query either.
 */
import { onCardsChanged, onCardsRunning } from "../common/lib/cardsChanged";
import { isPermissionRefusal } from "../common/lib/wireErrors";
import {
  whisparrSyncGetLibraryStatus,
  type LibraryCardKind,
  type LibraryCardReading,
  type LibraryStatusRefusalKind,
  type MetadataSource,
} from "../wire";
import {
  createBatchCoalescer,
  type BatchCoalescer,
  type FetchedBatch,
} from "./batchCoalescerLogic";

/**
 * Why a page could not be answered for, including the reasons the browser establishes itself.
 *
 * `LibraryStatusRefusalKind` is the server's vocabulary. A request that produced no body carries a
 * reason of its own rather than one naming a conclusion nobody reached. Cove refusing the caller
 * for want of a permission is told apart, because reading again meets the same refusal.
 */
export type LibraryPageRefusal =
  LibraryStatusRefusalKind | "statusCouldNotBeRead" | "statusNotPermitted";

interface KindRecord {
  readonly cards: BatchCoalescer<LibraryCardReading>;
  /** The cards a run this browser started is still working through. */
  readonly running: Set<number>;
  /** The first reason the page's requests established. It outlives the cards it was read for. */
  refusal: LibraryPageRefusal;
  /** The source the cards were last looked up in, so a card with no reading can name its link. */
  source: MetadataSource | null;
  /** How many status rows are on screen. */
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

// What a reader subscribes over. A snapshot of the facts is a fresh object on every read, which a
// subscription cannot compare and so re-renders forever.
let version = 0;

function emit(): void {
  version++;
  for (const listener of listeners) listener();
}

/** How many times the answers have changed. Stable between changes, so a subscription can hold it. */
export function cardStatusVersion(): number {
  return version;
}

/** Subscribes to every change: a settled batch, a page-level reason, and how many cards asked. */
export function subscribeCardStatus(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

// `noAnswersHeld` is true when no card of this kind on screen has an answer yet, and the kind's
// reason is dropped there. While one answered card is on screen the reason belongs to its page.
async function readBatch(
  kind: LibraryCardKind,
  keys: string[],
  noAnswersHeld: boolean,
): Promise<FetchedBatch<LibraryCardReading>> {
  const record = records[kind];
  if (noAnswersHeld) record.refusal = "none";

  // A page over the route's bound is read across several requests, so a later request never
  // overwrites the reason an earlier one established.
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
      moreNotAnswered: view.moreNotAnswered ?? false,
    };
  } catch (error) {
    // Every way the request itself can fail lands here, and each draws no badge on any card.
    // Without a reason on the page, the control was pressed and nothing happened.
    refuse(isPermissionRefusal(error) ? "statusNotPermitted" : "statusCouldNotBeRead");
    throw error;
  }
}

/**
 * Registers one card and returns the release its component calls when it unmounts.
 *
 * Both ends emit, because the registered count is what the toolbar control reads to tell a display
 * mode that mounts no card from one that mounts cards the extension cannot speak for.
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
 * Registers a status row for `kind` and returns the release its component calls when it unmounts.
 * The row is where a page's reason and the control that reads it again are drawn.
 */
export function registerStatusRow(kind: LibraryCardKind): () => void {
  records[kind].rows++;
  emit();

  return () => {
    records[kind].rows--;
    emit();
  };
}

/**
 * Reads every card of `kind` on screen again, for a page whose read answered nothing.
 *
 * The page-level reason is dropped with the answers, because the read that follows establishes its
 * own.
 */
export function rereadCardStatusPage(kind: LibraryCardKind): void {
  records[kind].refusal = "none";
  records[kind].cards.rereadAll();
}

// Subscribed at module scope, for the lifetime of the bundle: an announcement can arrive while no
// card is mounted, and a run can start and end in that time.
//
// Narrowed to the named cards rather than the whole page, so repainting a page over one changed card
// spends no read on the rest. A page with a reason in force is read again whole: the reason covers
// every card with no answer, so a read of the named cards alone cannot replace it.
onCardsChanged((kind, coveIds) => {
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
  /**
   * Whether the card keeps the empty line of its badge while it has nothing to draw there, so it
   * does not change height when an answer arrives.
   *
   * An unfinished read can still answer. A failed one can only be read again from the row, so a card
   * on a page with no row, such as Cove's home page, gives the line up. So does a card no read can
   * answer until the connection or the account changes.
   */
  readonly keepsLine: boolean;
  /** The source the card was looked up in, or null before an answer named one. */
  readonly source: MetadataSource | null;
}

/** What is known of one card. */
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
  /**
   * What the instance holds for every answered card still on screen, in no particular order. A null
   * entry is a card the read answered nothing for.
   */
  readonly answers: readonly (LibraryCardReading | null)[];
  /** How many cards of the kind are on the page, answered or not. */
  readonly registered: number;
  /** The source the cards were looked up in, or null before an answer named one. */
  readonly source: MetadataSource | null;
  /** Why the page could not be answered for, or "none" where it was. */
  readonly refusal: LibraryPageRefusal;
}

/** What is known of all the cards of one kind on screen. */
export function pageStatusOf(kind: LibraryCardKind): PageStatus {
  const { cards, source, refusal } = records[kind];
  return { answers: cards.answered(), registered: cards.registered(), source, refusal };
}
