/**
 * The one Whisparr menu: a panel of rows to choose from, opened from the entity control, the
 * Missing tab's add control or a selection bar.
 *
 * Portaled to the document and placed against the viewport, because the host clips its entity hero
 * and an overlay inside it would be cut to that rectangle.
 *
 * An unavailable row is `aria-disabled` rather than `disabled`, so the arrow keys still reach it and
 * a reader hears its reason in its name. The answer to the last gesture sits inside the panel and
 * outside the `menu` role, which admits menu items, groups and separators only.
 */
import { Fragment, useId, useLayoutEffect, useRef, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { ExternalLink, X } from "lucide-react";
import { HELPER_CLASS, useOverlayKeys } from "@cove-extensions/ui-shared";

import type { WhisparrEntityState } from "../../wire";
import { BULK_CLOSE, nameWithReason, OPEN_IN_WHISPARR, TRY_AGAIN } from "./copy";
import { DisabledControl } from "./DisabledControl";
import { MarkedLine, type LineMark } from "./MarkedLine";
import { Notice, type NoticeText } from "./Notice";
import { StateChip } from "./StateChip";
import { PANEL_WIDTH, useAnchoredTo, type Anchor } from "./useAnchoredTo";
import { WhisparrHeading } from "./WhisparrHeading";

export type RowIcon = (props: Readonly<{ className: string }>) => ReactNode;

export interface ChoiceRow {
  readonly key: string;
  readonly label: string;
  readonly icon: RowIcon;
  /**
   * What the row does that its name does not say, or null where the name says it all. Read as the
   * row's description, not its name.
   */
  readonly detail: string | null;
  /** Why the row cannot be chosen, or null where it can. */
  readonly reason?: string | null;
  /** The row's state where it is one of a set of exclusive options. Omitted on any other row. */
  readonly checked?: boolean;
  /** Draws a divider above the row, so it starts a group of its own. */
  readonly startsGroup?: boolean;
}

/** What the panel states above its rows: a problem or a result in a box, or one small line. */
export type ChoiceNotice =
  | { readonly kind: "box"; readonly tone: "problem" | "info"; readonly text: NoticeText }
  | { readonly kind: "line"; readonly mark: LineMark | null; readonly sentence: string };

interface TryAgain {
  readonly reason: string | null;
  readonly onPress: () => void;
}

const ROW_CLASS =
  "flex w-full items-start gap-2 px-3 text-left text-sm text-foreground transition-colors hover:bg-card focus-visible:bg-card-hover focus:outline-none";

// A row of one line is as tall to press as a row with a detail is to read.
const ONE_LINE_ROW_CLASS = `${ROW_CLASS} py-3`;
const DETAILED_ROW_CLASS = `${ROW_CLASS} py-2`;

const HEADING_CLASS = "text-xs font-medium uppercase tracking-wide text-secondary";

const GLYPH_CLASS = "mt-0.5 h-4 w-4 shrink-0 text-secondary";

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
  /** Whether any row in the panel is a radio, so every row keeps the column and labels align. */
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
        className={`${RADIO_CLASS} ${row.checked ? "border-accent bg-accent" : "border-border"}`}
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
      <row.icon className={GLYPH_CLASS} />
      <span className="flex min-w-0 flex-1 flex-col">
        <span>{row.label}</span>
        {detail !== null && (
          <span id={detailId} className={HELPER_CLASS}>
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
  coveLinks,
  onFollow,
}: Readonly<{
  notice: ChoiceNotice;
  tryAgain: TryAgain | null;
  coveLinks: boolean;
  onFollow: () => void;
}>) {
  if (notice.kind === "line") {
    return (
      <MarkedLine
        mark={notice.mark}
        sentence={notice.sentence}
        coveLinks={coveLinks}
        onFollow={onFollow}
      />
    );
  }
  return (
    <Notice tone={notice.tone} text={notice.text} coveLinks={coveLinks} onFollow={onFollow}>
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
  coveLinks,
  onChoose,
  anchor,
}: Readonly<{
  /** The name the menu announces. The panel's visible heading is the product's name. */
  name: string;
  /** What Whisparr has for the entity, beside the heading, or null where no state is stated. */
  state?: WhisparrEntityState | null;
  rows: readonly TRow[];
  /** The entity's page in Whisparr, which the last row opens in a new tab, or null for no such row. */
  whisparrUrl?: string | null;
  /** What the panel states above its rows, or null where there is nothing to say. */
  notice: ChoiceNotice | null;
  /** The control in the box that asks again, or null where a new answer would be the same. */
  tryAgain?: TryAgain | null;
  /** Facts the panel states between its heading and its notice. */
  children?: ReactNode;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
  /** Called with the chosen row, or null when the reader leaves without choosing. */
  onChoose: (row: TRow | null) => void;
  /**
   * The control that opened the panel. One given as a ref is also left out of the outside presses that
   * close the panel, so a press on it does not close and reopen it in one gesture. Undefined
   * centres the panel.
   */
  anchor: Anchor | undefined;
}>) {
  const panel = useRef<HTMLDivElement>(null);
  const placement = useAnchoredTo(anchor, panel);

  useOverlayKeys(panel, {
    onClose: () => {
      onChoose(null);
    },
    nav: "menu",
    excludeRefs: anchor !== undefined && "current" in anchor ? [anchor] : [],
    restoreFocus: true,
  });

  // What can be pressed changes while the panel is open, and the control that held focus can go with
  // it, which leaves focus on the page. The first one takes it, so the panel and its live region stay
  // mounted.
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
  const leave = () => {
    onChoose(null);
  };

  // Mounted before any sentence arrives, because a screen reader announces a change to a region it
  // already knows and not a region that appears with its text in it. A sentence the panel opens
  // with is not announced, so on a panel with no row the link or the Close row that takes focus has it
  // as its description. Under the heading, so a panel taller than the window does not scroll it out of
  // sight.
  const status = (
    <div
      role="status"
      aria-live="polite"
      id={noticeId}
      className={notice === null ? undefined : "px-3 pb-2"}
    >
      {notice !== null && (
        <PanelNotice notice={notice} tryAgain={tryAgain} coveLinks={coveLinks} onFollow={leave} />
      )}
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
      {/* A group only while no menu names the panel. The element stays, so the live region in it does. */}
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
            {rows.map((row, index) => (
              <Fragment key={row.key}>
                {row.startsGroup === true && index > 0 && <Separator />}
                <Row row={row} radioColumn={radioColumn} onChoose={onChoose} />
              </Fragment>
            ))}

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
