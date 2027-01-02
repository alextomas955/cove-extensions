/**
 * The one Whisparr menu. Portaled to the document, because Cove clips its entity hero and an
 * overlay inside it would be cut off.
 *
 * An unavailable row is `aria-disabled` rather than `disabled`, so the arrow keys still reach it
 * and a screen reader reads its reason. The notice sits outside the `menu` role, which admits only
 * menu items, groups and separators.
 */
import { Fragment, useId, useLayoutEffect, useRef, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { ExternalLink, X } from "lucide-react";
import { HELPER_CLASS, useOverlayKeys } from "@cove-extensions/ui-shared";

import type { WhisparrEntityState } from "../../wire";
import { BULK_CLOSE, nameWithReason, OPEN_IN_WHISPARR, TRY_AGAIN } from "./copy";
import { DisabledControl } from "./DisabledControl";
import type { NameInSentence } from "./LineText";
import { MarkedLine, type LineMark } from "./MarkedLine";
import { Notice, type NoticeText } from "./Notice";
import { StateChip } from "./StateChip";
import { PANEL_WIDTH, useAnchoredTo, type Anchor } from "./useAnchoredTo";
import { WhisparrHeading } from "./WhisparrHeading";

export type RowIcon = (props: Readonly<{ className: string }>) => ReactNode;

export interface ChoiceRow {
  readonly key: string;
  readonly label: string;
  /** Left out where only the radio marks tell the rows apart. */
  readonly icon?: RowIcon;
  /** What the row does that its name does not say. Read as the row's description. */
  readonly detail: string | null;
  /** Why the row cannot be chosen, or null where it can. */
  readonly reason?: string | null;
  /** Set only on a row that is one of a set of exclusive options. */
  readonly checked?: boolean;
  readonly startsGroup?: boolean;
  /** Drawn below the link to Whisparr. */
  readonly belowLink?: boolean;
}

export type ChoiceNotice =
  | { readonly kind: "box"; readonly tone: "problem" | "info"; readonly text: NoticeText }
  | {
      readonly kind: "line";
      readonly mark: LineMark | null;
      readonly sentence: string;
      readonly figures?: string;
      readonly name?: NameInSentence;
    };

interface TryAgain {
  readonly reason: string | null;
  readonly onPress: () => void;
}

const ROW_CLASS =
  "flex w-full items-start gap-2 px-3 text-left text-sm text-foreground transition-colors hover:bg-card focus-visible:bg-card-hover focus:outline-none";

const ONE_LINE_ROW_CLASS = `${ROW_CLASS} py-3`;
const DETAILED_ROW_CLASS = `${ROW_CLASS} py-2`;

const HEADING_CLASS = "text-xs font-medium uppercase tracking-wide text-secondary";

const GLYPH_CLASS = "mt-0.5 h-4 w-4 shrink-0 text-secondary";

// With no colour of its own the border takes the colour of the text. Cove's border tokens are too
// faint to show a circle.
const RADIO_CLASS = "mt-1 h-3.5 w-3.5 shrink-0 rounded-full border";

function Separator() {
  return <hr className="my-1 border-t border-border" />;
}

function Row<TRow extends ChoiceRow>({
  row,
  radioColumn,
  onChoose,
}: Readonly<{
  row: TRow;
  /** Every row then keeps the column, so the labels align. */
  radioColumn: boolean;
  onChoose: (row: TRow) => void;
}>) {
  const detailId = useId();
  const reason = row.reason ?? null;
  const { detail } = row;
  const named = reason === null ? undefined : nameWithReason(row.label, reason);
  const rowClass = detail === null ? ONE_LINE_ROW_CLASS : DETAILED_ROW_CLASS;

  let radio: ReactNode = null;
  if (row.checked !== undefined) {
    radio = (
      <span
        className={`${RADIO_CLASS} ${row.checked ? "border-accent bg-accent" : "text-secondary"}`}
      />
    );
  } else if (radioColumn) {
    radio = <span className="h-3.5 w-3.5 shrink-0" />;
  }

  return (
    <button
      type="button"
      role={row.checked === undefined ? "menuitem" : "menuitemradio"}
      aria-checked={row.checked}
      aria-disabled={reason === null ? undefined : "true"}
      // The detail sits inside the button, so the name is stated and does not take it in.
      aria-label={named ?? (detail === null ? undefined : row.label)}
      // A detail that is the reason is already in the name.
      aria-describedby={detail === null || detail === reason ? undefined : detailId}
      title={named}
      onClick={() => {
        if (reason === null) onChoose(row);
      }}
      className={reason === null ? rowClass : `${rowClass} opacity-60`}
    >
      {radio}
      {row.icon !== undefined && <row.icon className={GLYPH_CLASS} />}
      <span className="flex min-w-0 flex-1 flex-col">
        <span>{row.label}</span>
        {detail !== null && (
          <span id={detailId} className={HELPER_CLASS} style={{ overflowWrap: "anywhere" }}>
            {detail}
          </span>
        )}
      </span>
    </button>
  );
}

function PanelNotice({
  notice,
  tryAgain,
  onFollow,
}: Readonly<{
  notice: ChoiceNotice;
  tryAgain: TryAgain | null;
  onFollow: () => void;
}>) {
  if (notice.kind === "line") {
    const { mark, sentence, figures, name } = notice;
    return (
      <MarkedLine
        mark={mark}
        sentence={sentence}
        figures={figures}
        name={name}
        onFollow={onFollow}
      />
    );
  }
  return (
    <Notice tone={notice.tone} text={notice.text} onFollow={onFollow}>
      {tryAgain !== null && (
        <DisabledControl
          name={TRY_AGAIN}
          reason={tryAgain.reason}
          onClick={tryAgain.onPress}
          variant="ghost"
          fill
        />
      )}
    </Notice>
  );
}

export function ChoiceOverlay<TRow extends ChoiceRow>({
  name,
  state = null,
  rows,
  whisparrUrl = null,
  notice,
  tryAgain = null,
  children,
  onChoose,
  anchor,
}: Readonly<{
  /** The visible heading is only "Whisparr". */
  name: string;
  /** Null where no state is stated. */
  state?: WhisparrEntityState | null;
  rows: readonly TRow[];
  /** A row under the others opens it in a new tab. */
  whisparrUrl?: string | null;
  notice: ChoiceNotice | null;
  /** Null where a new answer would be the same. */
  tryAgain?: TryAgain | null;
  children?: ReactNode;
  /** Null when the user leaves without choosing. */
  onChoose: (row: TRow | null) => void;
  /**
   * Undefined centres the panel. A ref is left out of the outside presses that close the panel, so
   * a press on that control does not close and reopen it in one gesture.
   */
  anchor: Anchor | undefined;
}>) {
  const panel = useRef<HTMLDivElement>(null);
  const placement = useAnchoredTo(anchor, panel);

  useOverlayKeys(panel, {
    onClose: () => onChoose(null),
    nav: "menu",
    excludeRefs: anchor !== undefined && "current" in anchor ? [anchor] : [],
    restoreFocus: true,
  });

  // The control that held focus can go while the panel is open, which leaves focus on the page. The
  // first one left takes it.
  const pressable = [...rows.map((row) => row.key), tryAgain === null ? "" : TRY_AGAIN].join("\n");
  useLayoutEffect(() => {
    const root = panel.current;
    if (root === null || root.contains(document.activeElement)) return;
    const first =
      root.querySelector<HTMLElement>('[role^="menuitem"]') ?? root.querySelector("button");
    first?.focus();
  }, [pressable]);

  const noticeId = useId();
  const radioColumn = rows.some((row) => row.checked !== undefined);
  const empty = rows.length === 0 && whisparrUrl === null;
  const offersOnlyTryAgain = empty && tryAgain !== null;
  const leave = () => onChoose(null);

  const drawn = (row: TRow) => (
    <Fragment key={row.key}>
      {row.startsGroup === true && row !== rows[0] && <Separator />}
      <Row row={row} radioColumn={radioColumn} onChoose={onChoose} />
    </Fragment>
  );

  // Mounted before any sentence arrives, because a screen reader announces a change to a region it
  // already knows. A sentence the panel opens with is not announced, so on a panel with no row the
  // control that takes focus has it as its description.
  const status = (
    <div
      role="status"
      aria-live="polite"
      id={noticeId}
      className={notice === null ? undefined : "px-3 pb-2"}
    >
      {notice !== null && <PanelNotice notice={notice} tryAgain={tryAgain} onFollow={leave} />}
    </div>
  );

  return createPortal(
    <div
      ref={panel}
      style={{
        position: "fixed",
        ...placement.at,
        width: PANEL_WIDTH,
        maxHeight: placement.availableHeight ?? undefined,
        overflowY: "auto",
        zIndex: 60,
      }}
      className="rounded-lg border border-border bg-surface py-1 shadow-xl"
    >
      {/* A group only while no menu names the panel. The element stays, so the live region in
          it does. */}
      <fieldset
        role={offersOnlyTryAgain ? undefined : "none"}
        aria-label={offersOnlyTryAgain ? name : undefined}
        className="flex min-w-0 flex-col"
      >
        <div className="flex items-center justify-between gap-2 px-3 py-2">
          <WhisparrHeading className={HEADING_CLASS} />
          {state !== null && <StateChip state={state} />}
        </div>

        {children != null && <div className="px-3 pb-2">{children}</div>}

        {status}

        {!offersOnlyTryAgain && (
          <div role="menu" aria-label={name} className="flex flex-col">
            {rows.filter((row) => row.belowLink !== true).map(drawn)}

            {whisparrUrl !== null && (
              <>
                <Separator />
                <a
                  role="menuitem"
                  href={whisparrUrl}
                  target="_blank"
                  rel="noreferrer"
                  aria-describedby={rows.length === 0 && notice !== null ? noticeId : undefined}
                  onClick={leave}
                  className={ONE_LINE_ROW_CLASS}
                >
                  {radioColumn && <span className="h-3.5 w-3.5 shrink-0" />}
                  <ExternalLink className={GLYPH_CLASS} aria-hidden="true" />
                  <span className="flex-1">{OPEN_IN_WHISPARR}</span>
                </a>
              </>
            )}

            {rows.filter((row) => row.belowLink === true).map(drawn)}

            {empty && (
              <button
                type="button"
                role="menuitem"
                aria-describedby={notice === null ? undefined : noticeId}
                onClick={leave}
                className={ONE_LINE_ROW_CLASS}
              >
                <X className={GLYPH_CLASS} aria-hidden="true" />
                <span className="flex-1">{BULK_CLOSE}</span>
              </button>
            )}
          </div>
        )}
      </fieldset>
    </div>,
    document.body,
  );
}
