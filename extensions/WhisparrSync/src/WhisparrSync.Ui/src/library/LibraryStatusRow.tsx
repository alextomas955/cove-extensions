/**
 * The full-width row under a list toolbar: how many cards on the page are in each state.
 *
 * It asks for nothing. Every figure comes from the answers the badges already hold, so the row
 * cannot report a page the badges are not drawing. A page that could not be answered for states
 * its reason here as well as on the toolbar control, because a button title is read only on hover.
 */
import { useEffect, useState, type CSSProperties, type ReactNode } from "react";
import { ChevronDown, ChevronUp } from "lucide-react";
import { Spinner, StatusPill } from "@cove-extensions/ui-shared";

import { useCanOpenSettings, useSetupReadAgain } from "../common/lib/useSetupReadiness";
import {
  CHECKING_WHISPARR,
  NO_PLACE_FOR_A_CARD_STATUS_HERE,
  noUsableIdHelp,
  ON_SCREEN,
  ON_THIS_PAGE,
  TRY_AGAIN,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { Notice, noticeTextOf } from "../common/ui/Notice";
import { OFF_SCREEN } from "../common/ui/offScreen";
import { StateGlyph } from "../common/ui/StateGlyph";
import {
  FILE_MARKER,
  NOT_LINKED_MARKER,
  STATE_VOCABULARY,
  type StateDescription,
} from "../common/ui/stateVocabularyLogic";
import { WhisparrHeading } from "../common/ui/WhisparrHeading";
import type { LibraryCardKind, WhisparrEntityState } from "../wire";
import { DownloadedMark } from "./CardStatusBadge";
import { registerStatusRow, rereadCardStatusPage } from "./cardStatusStore";
import {
  cardsHaveNoSlot,
  drawsOnlyNearbyCards,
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

const SENTENCE_CLASS = "text-xs text-secondary";

// One height for every one-line content, so the cards below do not move when the answers arrive.
const STRIP_STYLE: CSSProperties = { minHeight: 42 };

// The same pill the cards draw, so the row is the key to the marks below it.
function CountPill({
  description,
  count,
  children,
}: Readonly<{ description: StateDescription; count: number; children?: ReactNode }>) {
  return (
    <StatusPill variant={description.variant} icon={<StateGlyph iconKey={description.iconKey} />}>
      <span className="font-semibold tabular-nums text-foreground">{count}</span>
      <span className="text-secondary">{description.label}</span>
      {children}
    </StatusPill>
  );
}

function Checking() {
  return (
    <span className={`inline-flex items-center gap-2 ${SENTENCE_CLASS}`}>
      <Spinner />
      {CHECKING_WHISPARR}
    </span>
  );
}

function Strip({ children }: Readonly<{ children: ReactNode }>) {
  return (
    <div
      className="flex flex-wrap items-center gap-x-3 gap-y-2 rounded-lg border border-border bg-card/80 px-3 py-2"
      style={STRIP_STYLE}
    >
      <h2 className="flex">
        <WhisparrHeading className="text-xs font-medium uppercase tracking-wide text-secondary" />
      </h2>
      {children}
    </div>
  );
}

type Props = Readonly<ListContext>;

function LibraryStatusRow({
  kind,
  totalCount,
  isLoading,
  filter,
  listKey,
}: Props & { kind: LibraryCardKind }) {
  const on = useLibraryStatusOn();
  const { tally, registered, answered, source, refusal } = useLibraryTally(kind, on);
  const settled = useRegistrationsSettled(on);
  const setupAgain = useSetupReadAgain();
  const [helpOpen, setHelpOpen] = useState(false);

  useEffect(() => (on ? registerStatusRow(kind) : undefined), [on, kind]);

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
  const scope = drawsOnlyNearbyCards(filter?.perPage, totalCount) ? ON_SCREEN : ON_THIS_PAGE;

  // Where the row states a reason, a card of unknown status is one the reason is about, and it
  // draws no mark.
  const states = PILL_ORDER.filter(
    (state) =>
      tally.states[state] > 0 &&
      (kind === "video" || state !== "excluded") &&
      (state !== "statusUnknown" || refusalSentence === null),
  );
  // The cards nothing was asked about. Without it the figures account for fewer cards than the page
  // holds, and a reader cannot tell the difference from a read that went missing. Where the row
  // states a reason, a card with no answer can be one whose read failed, so none is counted.
  const notLinked = refusalSentence === null ? answered - tally.counted : 0;
  // Beside the states, not among them: a monitored and an unmonitored card can each hold a file, so
  // it partitions nothing. Scene cards only, because no studio or performer answer carries one, so a
  // figure there would read as none held when nothing was ever asked.
  const files = kind === "video" ? tally.inLibrary : 0;

  // A missing permission is no fault to put right on this page, so it is stated as plain text.
  const plainReason = refusal === "statusNotPermitted" ? refusalSentence : null;

  let strip: ReactNode = null;
  if (registered === 0) {
    if (noSlot) {
      strip = <p className={SENTENCE_CLASS}>{NO_PLACE_FOR_A_CARD_STATUS_HERE}</p>;
    } else if (isLoading === true || (totalCount > 0 && !settled)) {
      strip = <Checking />;
    }
  } else if (refused) {
    strip = plainReason === null ? null : <p className={SENTENCE_CLASS}>{plainReason}</p>;
  } else if (answered === 0) {
    strip = <Checking />;
  } else {
    // A figure still climbing is held back from full strength, and settles into it once the read is
    // done. It never carries the meaning by itself - the spinner and its sentence do that - so a
    // reader who cannot see the difference loses nothing.
    strip = (
      <>
        <span className={SENTENCE_CLASS}>{scope}</span>
        <span
          className={`flex flex-wrap items-center gap-2 transition-opacity ${counting ? "opacity-60" : ""}`}
        >
          {states.map((state) => (
            <CountPill
              key={state}
              description={STATE_VOCABULARY[state]}
              count={tally.states[state]}
            />
          ))}
          {notLinked === 0 ? null : (
            <button
              type="button"
              aria-expanded={helpOpen}
              onClick={() => {
                setHelpOpen(!helpOpen);
              }}
              className="inline-flex min-h-11 items-center rounded-full py-px sm:min-h-0"
            >
              <CountPill description={NOT_LINKED_MARKER} count={notLinked}>
                {helpOpen ? (
                  <ChevronUp className="h-3.5 w-3.5" aria-hidden="true" />
                ) : (
                  <ChevronDown className="h-3.5 w-3.5" aria-hidden="true" />
                )}
              </CountPill>
            </button>
          )}
          {files === 0 ? null : (
            <span className="inline-flex border-l border-border pl-3">
              <DownloadedMark count={files} />
            </span>
          )}
        </span>
        {/* A page is answered a batch at a time, so a subtotal is on screen well before the read
            finishes and reads exactly like a finished one. */}
        {counting ? <Checking /> : null}
        {notLinked > 0 && helpOpen ? (
          <p className={`w-full ${SENTENCE_CLASS}`}>{noUsableIdHelp(kind, source)}</p>
        ) : null}
        {plainReason === null ? null : <p className={`w-full ${SENTENCE_CLASS}`}>{plainReason}</p>}
      </>
    );
  }

  // The server holds a setup reading that found Whisparr unreachable for some seconds and answers
  // every card read from it, so the setup is read again before the cards are.
  const notice =
    refusalSentence === null || plainReason !== null ? null : (
      <Notice
        tone="problem"
        text={noticeTextOf(refusalSentence)}
        coveLinks={coveLinks}
        wide
        heading="h2"
      >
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
            className="shrink-0 justify-center"
          />
        ) : null}
      </Notice>
    );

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
        <p>{scope}</p>
        <ul>
          {states.map((state) => (
            <li key={state}>
              {tally.states[state]} {STATE_VOCABULARY[state].label}
            </li>
          ))}
          {notLinked === 0 ? null : (
            <li>
              {notLinked} {NOT_LINKED_MARKER.label}
            </li>
          )}
          {files === 0 ? null : (
            <li>
              {files} {FILE_MARKER.label}
            </li>
          )}
        </ul>
        {refusalSentence === null ? null : <p>{refusalSentence}</p>}
      </>
    );
  }

  return (
    <>
      {strip === null && notice === null ? null : (
        // The toolbar of a list page is inset from its container, and the one in a detail page is not.
        <div className={`space-y-1 ${listKey === undefined ? "mx-1 mt-1" : ""}`}>
          {strip === null ? null : <Strip>{strip}</Strip>}
          {notice}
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
