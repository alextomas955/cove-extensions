/**
 * The full-width row under a list toolbar: how many cards on the page are in each state.
 *
 * It asks for nothing. Every figure comes from the answers the badges already hold, so the row
 * cannot report a page the badges are not drawing. A page that could not be answered for states
 * its reason here as well as on the toolbar control, because a button title is read only on hover.
 */
import type { ReactNode } from "react";
import { LABEL_CLASS, Spinner, StatusPill } from "@cove-extensions/ui-shared";

import { useCanOpenSettings, useSetupReadAgain } from "../common/lib/useSetupReadiness";
import {
  CHECKING_WHISPARR,
  LIBRARY_COUNTS_ARE_FOR_THIS_PAGE,
  NO_PLACE_FOR_A_CARD_STATUS_HERE,
  notLinkedReason,
  STILL_COUNTING,
  TRY_AGAIN,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OFF_SCREEN } from "../common/ui/offScreen";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { StateGlyph } from "../common/ui/StateGlyph";
import {
  FILE_MARKER,
  NOT_LINKED_MARKER,
  STATE_VOCABULARY,
  type StateDescription,
} from "../common/ui/stateVocabularyLogic";
import { WhisparrHeading } from "../common/ui/WhisparrHeading";
import type { LibraryCardKind, WhisparrEntityState } from "../wire";
import { ReasonedMark } from "./CardStatusBadge";
import { rereadCardStatusPage } from "./cardStatusStore";
import {
  cardsHaveNoSlot,
  PAGE_REFUSAL_READS_AGAIN,
  PAGE_REFUSAL_SENTENCES,
  type ListContext,
} from "./libraryTallyLogic";
import { useLibraryStatusOn } from "./libraryToggleStore";
import { useLibraryTally } from "./useLibraryTally";
import { useRegistrationsSettled } from "./WhisparrLibraryToggle";

// The states that partition the answered cards, so the reader can add them up against the page's
// own total. `excluded` is drawn on scene rows only: the exclusion list is read for scenes alone,
// so a figure on a studio or performer row would claim something the instance was never asked.
const PILL_ORDER: readonly WhisparrEntityState[] = [
  "monitored",
  "unmonitored",
  "notAdded",
  "excluded",
  "statusUnknown",
];

const SENTENCE_CLASS = "inline-flex items-center gap-2 text-xs text-secondary";

interface Figure {
  readonly key: string;
  readonly description: StateDescription;
  readonly count: number;
  /** Why the cards in this figure were never asked about, where that is the figure's meaning. */
  readonly reason?: string;
}

// The same pill the cards draw, so the row is the key to the marks below it.
function CountPill({ figure }: Readonly<{ figure: Figure }>) {
  const pill = (
    <StatusPill
      variant={figure.description.variant}
      icon={<StateGlyph iconKey={figure.description.iconKey} />}
    >
      <span className="font-semibold tabular-nums text-foreground">{figure.count}</span>
      <span className="text-secondary">{figure.description.label}</span>
    </StatusPill>
  );
  return figure.reason === undefined ? (
    pill
  ) : (
    <ReasonedMark reason={figure.reason}>{pill}</ReasonedMark>
  );
}

type Props = Readonly<ListContext>;

function LibraryStatusRow({
  kind,
  totalCount,
  isLoading,
  listKey,
}: Props & { kind: LibraryCardKind }) {
  const on = useLibraryStatusOn();
  const { tally, registered, answered, source, refusal } = useLibraryTally(kind, on);
  const settled = useRegistrationsSettled(on);
  const setupAgain = useSetupReadAgain();

  // A page is read a batch at a time, so a reason can cover all of its cards or only some. It is
  // stated while any card on screen has no answer.
  const established = tally.counted - tally.states.statusUnknown;
  const refusalSentence = on && established < answered ? PAGE_REFUSAL_SENTENCES[refusal] : null;
  // With no card answered, the reason stands in place of the figures, because a row of zeroes would
  // contradict it. A page where every card is Not linked was not refused, so it still draws its
  // figures.
  const refused = refusalSentence !== null && established === 0;
  // Read only while the row states a refusal, so a page that refuses nothing asks nothing of its own.
  const coveLinks = useCanOpenSettings(refusalSentence !== null);

  if (!on) {
    return null;
  }

  const noSlot = settled && cardsHaveNoSlot({ registered, totalCount, isLoading, listKey });
  const counting = answered < registered;

  const figures: Figure[] = [
    // Where the row states a reason, a card of unknown status is one the reason is about, and it
    // draws no mark.
    ...PILL_ORDER.filter(
      (state) =>
        tally.states[state] > 0 &&
        (kind === "video" || state !== "excluded") &&
        (state !== "statusUnknown" || refusalSentence === null),
    ).map((state) => ({
      key: state,
      description: STATE_VOCABULARY[state],
      count: tally.states[state],
    })),
    // Beside the states, not among them: a monitored and an unmonitored card can each hold a file,
    // so it partitions nothing. Scene cards only, because no studio or performer answer carries
    // one, so a figure there would read as none held when nothing was ever asked.
    ...(kind !== "video" || tally.inLibrary === 0
      ? []
      : [{ key: "file", description: FILE_MARKER, count: tally.inLibrary }]),
    // The cards nothing was asked about. Without it the figures account for fewer cards than the
    // page holds, and a reader cannot tell the difference from a read that went missing. Where the
    // row states a reason, a card with no answer can be one whose read failed, so none is counted.
    ...(refusalSentence !== null || answered - tally.counted === 0
      ? []
      : [
          {
            key: "notLinked",
            description: NOT_LINKED_MARKER,
            count: answered - tally.counted,
            reason: notLinkedReason(kind, source),
          },
        ]),
  ];

  // The server holds a setup reading that found Whisparr unreachable for some seconds and answers
  // every card read from it, so the setup is read again before the cards are.
  const stated =
    refusalSentence === null ? null : (
      <>
        <RefusalNotice reason={refusalSentence} coveLinks={coveLinks} />
        {PAGE_REFUSAL_READS_AGAIN[refusal] ? (
          <DisabledControl
            name={TRY_AGAIN}
            reason={setupAgain.pending ? WAITING_FOR_WHISPARR : null}
            onClick={() => {
              setupAgain.readAgain(() => {
                rereadCardStatusPage(kind);
              });
            }}
            variant="ghost"
          />
        ) : null}
      </>
    );

  let body: ReactNode = null;
  if (registered === 0) {
    if (noSlot) {
      body = <span className={SENTENCE_CLASS}>{NO_PLACE_FOR_A_CARD_STATUS_HERE}</span>;
    }
  } else if (refused) {
    body = stated;
  } else if (answered === 0) {
    body = (
      <span className={SENTENCE_CLASS}>
        <Spinner />
        {CHECKING_WHISPARR}
      </span>
    );
  } else {
    // A figure still climbing is held back from full strength, and settles into it once the read is
    // done. It never carries the meaning by itself - the spinner and its sentence do that - so a
    // reader who cannot see the difference loses nothing.
    body = (
      <span className="flex flex-wrap items-center gap-2">
        <span
          className={`flex flex-wrap items-center gap-2 transition-opacity ${counting ? "opacity-60" : ""}`}
        >
          {figures.map((figure) => (
            <CountPill key={figure.key} figure={figure} />
          ))}
        </span>
        {/* A page is answered a batch at a time, so a subtotal is on screen well before the read
            finishes and reads exactly like a finished one. */}
        {counting ? (
          <span className="inline-flex items-center gap-1.5 text-xs text-secondary">
            <Spinner />
            {STILL_COUNTING}
          </span>
        ) : null}
        <span className="text-xs text-muted">{LIBRARY_COUNTS_ARE_FOR_THIS_PAGE}</span>
        {stated}
      </span>
    );
  }

  // The visible row changes on every batch. Only this copy is live, and it changes once the page
  // has settled, so a screen reader hears the result rather than every subtotal.
  let announced: ReactNode = null;
  if (registered === 0) {
    announced = noSlot ? NO_PLACE_FOR_A_CARD_STATUS_HERE : null;
  } else if (refused) {
    announced = refusalSentence;
  } else if (answered > 0 && !counting) {
    announced = (
      <>
        <ul>
          {figures.map((figure) => (
            <li key={figure.key}>
              {figure.count} {figure.description.label}
            </li>
          ))}
        </ul>
        <p>{LIBRARY_COUNTS_ARE_FOR_THIS_PAGE}</p>
        {refusalSentence === null ? null : <p>{refusalSentence}</p>}
      </>
    );
  }

  return (
    <>
      {body === null ? null : (
        <div
          // The toolbar of a list page is inset from its container, and the one in a detail page is not.
          className={`flex flex-wrap items-center gap-3 rounded-lg border border-border bg-card/80 px-3 py-2 ${
            listKey === undefined ? "mx-1 mt-1" : ""
          }`}
        >
          <WhisparrHeading className={LABEL_CLASS} />
          {body}
        </div>
      )}
      <div role="status" aria-live="polite" style={OFF_SCREEN}>
        {announced}
      </div>
    </>
  );
}

// The host spreads its list context as top-level props, the same context the toolbar control reads.

export function WhisparrVideoLibraryRow(props: Props) {
  return <LibraryStatusRow kind="video" {...props} />;
}

export function WhisparrStudioLibraryRow(props: Props) {
  return <LibraryStatusRow kind="studio" {...props} />;
}

export function WhisparrPerformerLibraryRow(props: Props) {
  return <LibraryStatusRow kind="performer" {...props} />;
}
