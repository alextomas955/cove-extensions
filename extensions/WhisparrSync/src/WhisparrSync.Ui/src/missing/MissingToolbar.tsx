/**
 * The bar above the grid: the tab's name and range, the search, the ordering, the facet
 * dropdowns, Refresh and the whole-catalogue control.
 *
 * Every control writes through the view writer the tab shell hands it, so a change reaches the
 * shell that refetches. This file parses no query string of its own.
 *
 * The catalogue prop is absent until a page has answered. Before that there is no range, no
 * ordering and no facet to offer, so the bar draws the two controls that need neither.
 *
 * The class strings below are Cove's own, transcribed from
 * `ui/src/components/listToolbarStyles.ts`, `DetailListToolbar.tsx` and `ListSearchControl.tsx`.
 * No stylesheet ships with this bundle, so a class the host does not emit renders nothing.
 */
import { useEffect, useId, useRef, useState } from "react";
import { createPortal } from "react-dom";
// `Search` here is the search box's own affordance, not the verb that asks Whisparr to look.
import { Search } from "lucide-react";

import {
  ACTION_REFRESH,
  MISSING_MONITOR_ALL,
  MISSING_SEARCH_PLACEHOLDER,
  MISSING_SORT_MENU,
  MISSING_TAB_HEADING,
  MISSING_UNMONITOR_ALL,
  MONITOR_ALL_HAS_NOTHING_TO_MARK,
  WAITING_FOR_WHISPARR,
  countLine,
  facetCoversEverything,
  monitorAllConfirmation,
  unmonitorAllConfirmation,
} from "../common/ui/copy";
import { OFF_SCREEN } from "../common/ui/offScreen";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";

const RefreshGlyph = VERB_GLYPH.refresh;
const MonitorGlyph = VERB_GLYPH.monitor;
const UnmonitorGlyph = VERB_GLYPH.unmonitor;
import type {
  MissingFacetMenu as FacetMenuView,
  MissingPageView,
  WhisparrEntityKind,
} from "../wire";
import { ConfirmDialog } from "@cove/runtime/components";
import {
  countLineParts,
  facetMenuRows,
  searchSettleDelayMs,
  sortOptionsFor,
  toggleFacetValue,
} from "./missingToolbarLogic";
import type { MissingView } from "./missingUrlLogic";

// Cove's own list toolbar surface.
const BAR_CLASS =
  "mb-3 flex w-full flex-wrap items-center gap-2 rounded-xl border border-border bg-surface/90 px-3 py-3 text-sm shadow-sm shadow-black/20 sm:px-2.5 sm:py-2";

// Cove's `toolbarSegmentClass`, wrapping so a narrow bar keeps the actions inside it.
const SEGMENT_CLASS =
  "flex min-h-10 flex-wrap items-center gap-1 rounded-lg border border-border bg-card/70 px-1.5 py-1 shadow-sm sm:min-h-0";

// Cove's `toolbarSelectClass`. `rounded-md` and not `rounded-xl`: a `rounded-xl border
// border-border` control meets the host's glass rule, which redeclares the border colour outside
// any pseudo-class and paints over the accent border a focused control takes.
const SELECT_CLASS =
  "min-h-10 rounded-md border border-border/60 bg-input px-2.5 py-2 text-sm text-foreground shadow-inner focus:outline-none focus:border-accent sm:min-h-[30px] sm:px-2 sm:py-1 sm:text-xs";

// Cove's `toolbarIconButtonClass`, widened for a label. Cove writes it for a square icon-only
// button, so its fixed minimum width, centring and square padding give way here. Its colours,
// border, hover and focus ring are Cove's own.
const ACTION_CLASS =
  "inline-flex min-h-10 items-center gap-1.5 rounded-md border border-transparent px-2.5 py-2 text-sm text-secondary hover:bg-card/80 hover:text-foreground focus:outline-none focus:border-accent disabled:cursor-not-allowed disabled:opacity-60 sm:min-h-0 sm:px-2 sm:py-1.5 sm:text-xs";

// Capped at Cove's own width, so a long source value cannot stretch the bar. The ring is added
// because the host redeclares a border colour outside any pseudo-class, so the focused border
// Cove's own field relies on is painted over and a keyboard user is left with nothing to see.
const DROPDOWN_CLASS = `max-w-[10rem] focus:ring-2 focus:ring-accent ${SELECT_CLASS}`;

// Cove's own search field, which dodges the glass rule the same way.
const SEARCH_INPUT_CLASS =
  "min-h-10 w-full rounded-lg border border-border bg-card/70 py-2 pl-8 pr-3 text-sm text-foreground placeholder:text-muted focus:border-accent focus:outline-none sm:min-h-0 sm:py-1.5 sm:pl-7 sm:text-xs";

// Cove's own leading glyph inside a search field.
const SEARCH_ICON_CLASS = "absolute left-2 top-1/2 h-3.5 w-3.5 -translate-y-1/2 text-muted";

export interface MissingToolbarCatalogue {
  readonly kind: WhisparrEntityKind;
  readonly view: MissingPageView;
}

export function MissingToolbar({
  view,
  onView,
  onRefresh,
  onMonitorAll,
  onUnmonitorAll,
  catalogue,
  setupReason,
  runUnderWay,
}: Readonly<{
  /** The view the address describes. */
  view: MissingView;
  /** Rewrites the address to describe `view`. */
  onView: (view: MissingView) => void;
  onRefresh: () => void;
  /** Marks everything the narrowing in the address covers, once the reader has confirmed. */
  onMonitorAll: () => void;
  /** Stops Whisparr wanting everything the same narrowing covers, once the reader has confirmed. */
  onUnmonitorAll: () => void;
  catalogue?: MissingToolbarCatalogue;
  /** Why nothing can be marked while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  /** Whether a run this browser started is still going, so a second one would overlap it. */
  runUnderWay: boolean;
}>) {
  const [text, setText] = useState(() => view.q);
  const [confirming, setConfirming] = useState<"monitor" | "unmonitor" | null>(null);
  const headingId = useId();

  // The last search this box wrote or adopted. It decides which of the two sides is behind: a
  // search that moved to something the box did not write came from outside, so the box takes it
  // up; anything else is the reader still typing, and the box keeps its own value.
  const written = useRef(view.q);

  // The box's own value is written by replacement once typing settles, so the back button leaves
  // the tab and does not step through half-typed searches. The page resets with it, because a
  // shorter answer would otherwise leave the reader on an empty page of a non-empty result.
  useEffect(() => {
    if (view.q !== written.current) {
      written.current = view.q;
      setText(view.q);
      return undefined;
    }

    if (text === view.q) return undefined;
    const timer = setTimeout(() => {
      written.current = text;
      onView({ ...view, q: text, page: 1 });
    }, searchSettleDelayMs);
    return () => {
      clearTimeout(timer);
    };
  }, [text, view, onView]);

  const sortRows =
    catalogue === undefined
      ? []
      : sortOptionsFor(catalogue.view.sorts, view.sort ?? catalogue.view.sortInForce);
  const sortInForce = sortRows.find((row) => row.selected);

  // A catalogue with nothing in it has no range, and the grid states why in place of a page of
  // cards, so the bar states no range either.
  const range = catalogue === undefined ? null : countLineParts(catalogue.view);

  // A refused read answers size 0 as well, so it leaves nothing to mark either.
  const nothingToMark = catalogue?.view.catalogueSize === 0;
  const runReason = runUnderWay ? WAITING_FOR_WHISPARR : null;
  const monitorAllReason =
    setupReason ?? runReason ?? (nothingToMark ? MONITOR_ALL_HAS_NOTHING_TO_MARK : null);

  return (
    <div role="toolbar" aria-labelledby={headingId} className={BAR_CLASS}>
      <div className="mr-auto flex min-w-0 items-center gap-2 pr-2">
        <h2 id={headingId} className="font-semibold text-foreground">
          {MISSING_TAB_HEADING}
        </h2>
        {range === null || range.total === 0 ? null : (
          // The range changes under a facet or a search without focus moving, so a live region
          // tells a screen-reader user what a sighted reader sees change.
          <span role="status" aria-live="polite" className="text-xs tabular-nums text-muted">
            {countLine(range.from, range.to, range.total, range.atCeiling)}
          </span>
        )}
      </div>

      {/* A full row on a narrow bar, where sharing one would leave a box too small to type in. */}
      <div className="relative w-full min-w-0 sm:w-auto sm:flex-1">
        <Search aria-hidden className={SEARCH_ICON_CLASS} />
        <input
          type="text"
          value={text}
          placeholder={MISSING_SEARCH_PLACEHOLDER}
          onChange={(event) => {
            setText(event.target.value);
          }}
          className={SEARCH_INPUT_CLASS}
        />
      </div>

      {sortRows.length > 0 ? (
        <select
          aria-label={MISSING_SORT_MENU}
          value={sortInForce?.value ?? ""}
          onChange={(event) => {
            onView({ ...view, sort: event.target.value || null, page: 1 });
          }}
          className={DROPDOWN_CLASS}
        >
          {sortInForce === undefined ? <option value="">{MISSING_SORT_MENU}</option> : null}
          {sortRows.map((row) => (
            <option key={row.value} value={row.value}>
              {row.label}
            </option>
          ))}
        </select>
      ) : null}

      {catalogue !== undefined
        ? catalogue.view.facets.map((menu) => (
            <FacetControl
              key={menu.key}
              menu={menu}
              selected={view.filters[menu.key] ?? null}
              onPick={(value) => {
                onView({
                  ...view,
                  filters: toggleFacetValue(view.filters, menu.key, value),
                  page: 1,
                });
              }}
            />
          ))
        : null}

      <div className={SEGMENT_CLASS}>
        <button type="button" onClick={onRefresh} className={ACTION_CLASS}>
          <RefreshGlyph className="h-3.5 w-3.5" />
          <span className="whitespace-nowrap">{ACTION_REFRESH}</span>
        </button>

        {/* A studio's and a performer's catalogue is bounded by the entity, so the server can walk
            it. A tag's spans the library and is unbounded, so the control is absent rather than
            disabled: nothing the reader can do would make it available. */}
        {catalogue === undefined || catalogue.kind === "tag" ? null : (
          <button
            type="button"
            onClick={() => {
              setConfirming("monitor");
            }}
            disabled={monitorAllReason !== null}
            title={monitorAllReason ?? undefined}
            className={ACTION_CLASS}
          >
            <MonitorGlyph className="h-3.5 w-3.5" />
            <span className="whitespace-nowrap">{MISSING_MONITOR_ALL}</span>
            {/* DisabledControl's host Button cannot draw the glyph, so the reason is composed the
                same way here. */}
            {monitorAllReason === null ? null : <span style={OFF_SCREEN}>{monitorAllReason}</span>}
          </button>
        )}

        {catalogue === undefined || catalogue.kind === "tag" ? null : (
          <button
            type="button"
            onClick={() => {
              setConfirming("unmonitor");
            }}
            disabled={monitorAllReason !== null}
            title={monitorAllReason ?? undefined}
            className={ACTION_CLASS}
          >
            <UnmonitorGlyph className="h-3.5 w-3.5" />
            <span className="whitespace-nowrap">{MISSING_UNMONITOR_ALL}</span>
            {monitorAllReason === null ? null : <span style={OFF_SCREEN}>{monitorAllReason}</span>}
          </button>
        )}
      </div>

      {confirming === null || catalogue === undefined
        ? null
        : // Portaled to the document, so no ancestor of this tab becomes the containing block of
          // a dialog that positions against the viewport and clips it to the grid.
          createPortal(
            <ConfirmDialog
              open
              // The host defaults this to true and paints the confirm button red. Either run flips
              // a flag and deletes or downloads nothing, so a red button would contradict the
              // message.
              destructive={false}
              title={confirming === "monitor" ? MISSING_MONITOR_ALL : MISSING_UNMONITOR_ALL}
              confirmLabel={confirming === "monitor" ? MISSING_MONITOR_ALL : MISSING_UNMONITOR_ALL}
              message={(confirming === "monitor"
                ? monitorAllConfirmation
                : unmonitorAllConfirmation)(catalogue.view.catalogueSize)}
              onConfirm={() => {
                if (confirming === "monitor") onMonitorAll();
                else onUnmonitorAll();
                setConfirming(null);
              }}
              onCancel={() => {
                setConfirming(null);
              }}
            />,
            document.body,
          )}
    </div>
  );
}

// The dropdown names the value in force, or what the facet covers while nothing is picked.
// Choosing that first entry clears the facet.
function FacetControl({
  menu,
  selected,
  onPick,
}: Readonly<{
  menu: FacetMenuView;
  selected: string | null;
  onPick: (value: string) => void;
}>) {
  const rows = facetMenuRows(menu, selected);

  return (
    <select
      aria-label={menu.label}
      value={selected ?? ""}
      onChange={(event) => {
        // The handler toggles, so clearing means naming the value that is already in force.
        onPick(event.target.value === "" ? (selected ?? "") : event.target.value);
      }}
      className={DROPDOWN_CLASS}
    >
      <option value="">{facetCoversEverything(menu.label)}</option>
      {rows.map((row) => (
        <option key={row.value} value={row.value}>
          {row.label}
        </option>
      ))}
    </select>
  );
}
