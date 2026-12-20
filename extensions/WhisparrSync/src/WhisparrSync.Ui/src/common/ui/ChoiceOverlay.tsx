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
import { ExternalLink, TriangleAlert, X } from "lucide-react";
import {
  HELPER_CLASS,
  hueColor,
  LABEL_CLASS,
  Spinner,
  StatusText,
  useLightScheme,
  useOverlayKeys,
  type StatusKind,
} from "@cove-extensions/ui-shared";

import { nameWithReason } from "./copy";
import { PlaceSentence } from "./PlaceSentence";
import { PANEL_WIDTH, useAnchoredTo, type Anchor } from "./useAnchoredTo";
import { WhisparrHeading } from "./WhisparrHeading";

export type RowIcon = (props: Readonly<{ className?: string }>) => ReactNode;

export interface ChoiceRow {
  readonly key: string;
  readonly label: string;
  readonly icon: RowIcon;
  /** What the row does that its name does not say. Read as its description, not its name. */
  readonly detail?: string | null;
  /** Why the row cannot be chosen, or null where it can. */
  readonly reason?: string | null;
  /** The row's state where it is one of a set of exclusive options. Omitted on any other row. */
  readonly checked?: boolean;
  /** Draws a divider above the row, so it starts a group of its own. */
  readonly startsGroup?: boolean;
}

/** A row that opens a page in Whisparr in a new tab, drawn after the choices. */
export interface ChoiceLink {
  readonly key: string;
  readonly label: string;
  readonly href: string;
}

/** The sentence the panel states above its rows. */
export interface ChoiceNotice {
  readonly kind: StatusKind;
  readonly sentence: string;
}

const ROW_CLASS =
  "flex w-full items-start gap-2 px-3 py-2 text-left text-sm text-foreground transition-colors hover:bg-card focus-visible:bg-card-hover focus:outline-none";

const GLYPH_CLASS = "mt-0.5 h-4 w-4 shrink-0 text-secondary";

const RADIO_CLASS = "mt-1 h-3.5 w-3.5 shrink-0 rounded-full border";

function Separator() {
  return <div role="separator" className="my-1 border-t border-border" />;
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
  const detail = row.detail ?? null;
  const named = reason === null ? undefined : nameWithReason(row.label, reason);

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
      aria-describedby={detail === null ? undefined : detailId}
      title={named}
      onClick={() => {
        if (reason === null) onChoose(row);
      }}
      className={reason === null ? ROW_CLASS : `${ROW_CLASS} opacity-60`}
    >
      {radio}
      <row.icon className={GLYPH_CLASS} />
      <span className="flex min-w-0 flex-1 flex-col">
        <span>{row.label}</span>
        {detail === null ? null : (
          <span id={detailId} className={HELPER_CLASS}>
            {detail}
          </span>
        )}
      </span>
    </button>
  );
}

export function ChoiceOverlay<TRow extends ChoiceRow>({
  name,
  rows,
  links = [],
  notice,
  busy = false,
  coveLinks,
  closeLabel,
  onChoose,
  anchor,
}: Readonly<{
  /** The name the menu announces. The panel's visible heading is the product's name. */
  name: string;
  rows: readonly TRow[];
  links?: readonly ChoiceLink[];
  /** What the panel states above its rows, or null where there is nothing to say. */
  notice: ChoiceNotice | null;
  /** A spinner beside the notice while the panel waits for an answer. */
  busy?: boolean;
  /** False for an account Cove shows no settings page to. */
  coveLinks?: boolean;
  /** The way out, drawn only on a panel with nothing to choose. */
  closeLabel: string;
  /** Called with the chosen row, or null when the reader leaves without choosing. */
  onChoose: (row: TRow | null) => void;
  /**
   * The control that opened the panel. An element is also left out of the outside presses that
   * close the panel, so a press on it does not close and reopen it in one gesture. Omit to centre
   * the panel.
   */
  anchor?: Anchor;
}>) {
  const panel = useRef<HTMLDivElement>(null);
  const placement = useAnchoredTo(anchor, panel);
  const light = useLightScheme();

  useOverlayKeys(panel, {
    onClose: () => {
      onChoose(null);
    },
    nav: "menu",
    excludeRefs: anchor !== undefined && "current" in anchor ? [anchor] : [],
    restoreFocus: true,
  });

  // Rows that arrive after the panel opened replace the row that held focus, which leaves focus on
  // the page. The first row takes it, so the panel and its live region stay mounted.
  const rowKeys = rows.map((row) => row.key).join("\n");
  useLayoutEffect(() => {
    const root = panel.current;
    if (root === null || root.contains(document.activeElement)) return;
    root.querySelector<HTMLElement>('[role^="menuitem"]:not([disabled])')?.focus();
  }, [rowKeys]);

  const noticeId = useId();
  const radioColumn = rows.some((row) => row.checked !== undefined);
  const nothingToChoose = rows.length === 0 && links.length === 0;
  const leave = () => {
    onChoose(null);
  };

  // Mounted before any sentence arrives, because a screen reader announces a change to a region it
  // already knows and not a region that appears with its text in it. A sentence the panel opens
  // with is not announced, so the Close row it explains takes it as its description. Under the
  // heading, so a panel taller than the window does not scroll it out of sight.
  const status = (
    <div
      role="status"
      aria-live="polite"
      className={notice === null ? undefined : "mb-1 border-b border-border px-3 pb-2"}
    >
      {notice === null ? null : (
        <span className="flex items-start gap-2">
          {busy ? <Spinner className="mt-0.5 h-3.5 w-3.5 shrink-0" /> : null}
          {!busy && notice.kind === "warning" ? (
            <TriangleAlert
              className="mt-0.5 h-3.5 w-3.5 shrink-0"
              style={{ color: hueColor("amber", light) }}
              aria-hidden="true"
            />
          ) : null}
          <span id={noticeId}>
            <StatusText kind={notice.kind}>
              <PlaceSentence sentence={notice.sentence} onFollow={leave} coveLinks={coveLinks} />
            </StatusText>
          </span>
        </span>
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
      className="flex flex-col rounded-lg border border-border bg-surface py-1 shadow-xl"
    >
      <div className="px-3 py-2">
        <WhisparrHeading className={LABEL_CLASS} />
      </div>

      {status}

      <div role="menu" aria-label={name} className="flex flex-col">
        {rows.map((row, index) => (
          <Fragment key={row.key}>
            {row.startsGroup === true && index > 0 ? <Separator /> : null}
            <Row row={row} radioColumn={radioColumn} onChoose={onChoose} />
          </Fragment>
        ))}

        {links.length === 0 ? null : <Separator />}
        {links.map((link) => (
          <a
            key={link.key}
            role="menuitem"
            href={link.href}
            target="_blank"
            rel="noreferrer"
            onClick={leave}
            className={ROW_CLASS}
          >
            {radioColumn ? <span className="h-3.5 w-3.5 shrink-0" /> : null}
            <ExternalLink className={GLYPH_CLASS} aria-hidden="true" />
            <span className="flex-1">{link.label}</span>
          </a>
        ))}

        {nothingToChoose ? (
          <button
            type="button"
            role="menuitem"
            aria-describedby={notice === null ? undefined : noticeId}
            onClick={leave}
            className={ROW_CLASS}
          >
            <X className={GLYPH_CLASS} aria-hidden="true" />
            <span className="flex-1">{closeLabel}</span>
          </button>
        ) : null}
      </div>
    </div>,
    document.body,
  );
}
