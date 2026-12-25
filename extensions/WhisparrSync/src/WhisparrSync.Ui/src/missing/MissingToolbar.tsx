/**
 * The bar above the grid: the range, the search, the ordering, the facet dropdowns, Refresh and
 * the whole-catalogue controls.
 *
 * Every control writes through the view writer the tab shell hands it, so a change reaches the
 * shell that refetches. This file parses no query string of its own.
 *
 * The catalogue prop is absent until a page has answered. Before that there is no range, no
 * ordering and no facet to offer.
 *
 * The class strings below are Cove's own, transcribed from
 * `ui/src/components/listToolbarStyles.ts`, `DetailListToolbar.tsx` and `ListSearchControl.tsx`.
 * No stylesheet ships with this bundle, so a class the host does not emit renders nothing.
 */
import { useEffect, useRef, useState } from "react";
// `Search` here is the search box's own affordance, not the verb that asks Whisparr to look.
import { Search } from "lucide-react";

import {
  ACTION_REFRESH,
  MISSING_LIST_IS_BEING_READ,
  MISSING_MONITOR_ALL,
  MISSING_SEARCH_PLACEHOLDER,
  MISSING_SORT_MENU,
  MISSING_TAB_HEADING,
  MISSING_UNMONITOR_ALL,
  MONITOR_ALL_HAS_NOTHING_TO_MARK,
  MONITOR_ALL_LIST_NOT_READ,
  WAITING_FOR_WHISPARR,
  canDownloadOwnedScenes,
  countLine,
  facetCoversEverything,
  monitorAllConfirmation,
  unmonitorAllConfirmation,
} from "../common/ui/copy";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import { DisabledControl } from "../common/ui/DisabledControl";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";

const RefreshGlyph = VERB_GLYPH.refresh;
const MonitorGlyph = VERB_GLYPH.monitor;
const UnmonitorGlyph = VERB_GLYPH.unmonitor;
import type {
  MissingFacetMenu as FacetMenuView,
  MissingPageView,
  WhisparrEntityKind,
} from "../wire";
import {
  countLineParts,
  facetMenuRows,
  searchSettleDelayMs,
  sortOptionsFor,
  toggleFacetValue,
} from "./missingToolbarLogic";
import { fillNames } from "./missingStatesLogic";
import type { MissingView } from "./missingUrlLogic";

// Cove's own list toolbar surface.
const BAR_CLASS =
  "mb-3 flex w-full flex-wrap items-center gap-2 rounded-xl border border-border bg-surface/90 px-3 py-3 text-sm shadow-sm shadow-black/20 sm:px-2.5 sm:py-2";

// Cove's bordered toolbar segment. One action per line on a narrow bar, so the segment never wraps
// half a row inside its border.
const SEGMENT_CLASS =
  "flex min-h-10 w-full flex-col gap-1 rounded-lg border border-border bg-card/70 px-1.5 py-1 shadow-sm sm:min-h-0 sm:w-auto sm:flex-row sm:items-center";

// An action inside the segment, which draws the border the action does not.
const SEGMENT_ACTION_CLASS =
  "min-h-10 items-center gap-1.5 rounded-md border border-transparent px-2.5 py-2 text-sm text-secondary hover:bg-card/80 hover:text-foreground focus:outline-none focus:border-accent aria-disabled:opacity-60 sm:min-h-0 sm:px-2 sm:py-1.5 sm:text-xs";

// Cove's `toolbarSelectClass`. `rounded-md` and not `rounded-xl`: a `rounded-xl border
// border-border` control meets the host's glass rule, which redeclares the border colour outside
// any pseudo-class and paints over the accent border a focused control takes.
const SELECT_CLASS =
  "min-h-10 rounded-md border border-border/60 bg-input px-2.5 py-2 text-sm text-foreground shadow-inner focus:outline-none focus:border-accent sm:min-h-[30px] sm:px-2 sm:py-1 sm:text-xs";

// Capped at Cove's own width, so a long source value cannot stretch the bar. The ring is added
// because the host redeclares a border colour outside any pseudo-class, so the focused border
// Cove's own field relies on is painted over and a keyboard user is left with nothing to see.
const DROPDOWN_CLASS = `max-w-[10rem] focus:ring-2 focus:ring-accent ${SELECT_CLASS}`;

// Cove's own search field, which dodges the glass rule the same way.
const SEARCH_INPUT_CLASS =
  "min-h-10 w-full rounded-lg border border-border bg-card/70 py-2 pl-8 pr-3 text-sm text-foreground placeholder:text-muted focus:border-accent focus:outline-none sm:min-h-0 sm:py-1.5 sm:pl-7 sm:text-xs";

// Cove's own leading glyph inside a search field.
const SEARCH_ICON_CLASS = "absolute left-2 top-1/2 h-3.5 w-3.5 -translate-y-1/2 text-muted";

export function MissingToolbar({
  view,
  onView,
  onRefresh,
  onMonitorAll,
  onUnmonitorAll,
  kind,
  catalogue,
  pageIsOutgoing,
  listIsIncomplete,
  provider,
  read,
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
  kind: WhisparrEntityKind;
  /** The last page that answered, absent before one has. */
  catalogue?: MissingPageView;
  /** The catalogue answered an earlier view, so its figures are not the current list's. */
  pageIsOutgoing: boolean;
  /** The notice above the bar says the list is incomplete, so a range over it would mislead. */
  listIsIncomplete: boolean;
  /** The source the page was read from. */
  provider: string;
  read: AsyncRead;
  /** Why nothing can be marked while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  /** Whether a run this browser started is still going, so a second one would overlap it. */
  runUnderWay: boolean;
}>) {
  const [text, setText] = useState(() => view.q);
  const [confirming, setConfirming] = useState<"monitor" | "unmonitor" | null>(null);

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
      : sortOptionsFor(catalogue.sorts, view.sort ?? catalogue.sortInForce);
  const sortInForce = sortRows.find((row) => row.selected);

  // A catalogue with nothing in it has no range, and the grid states why in place of a page of
  // cards, so the bar states no range either.
  const range = catalogue === undefined ? null : countLineParts(catalogue);

  // A refused read answers size 0 as well, so size alone cannot tell an empty list from an unread
  // one. Missing exclusions still leave a list to mark.
  const listNotRead =
    (read.failed && !read.hasContent) ||
    (catalogue !== undefined &&
      catalogue.refusal !== "none" &&
      catalogue.refusal !== "whisparrExclusionsNotRead");
  // A whole-list action covers the narrowing in the address, so the figure its confirmation states
  // has to come from that narrowing. A search still settling is about to change the address.
  const listIsChanging = catalogue === undefined || pageIsOutgoing || text !== view.q;
  const runReason = runUnderWay ? WAITING_FOR_WHISPARR : null;
  const listReason = listNotRead
    ? MONITOR_ALL_LIST_NOT_READ
    : listIsChanging
      ? MISSING_LIST_IS_BEING_READ
      : catalogue.catalogueSize === 0
        ? MONITOR_ALL_HAS_NOTHING_TO_MARK
        : null;
  const monitorAllReason = setupReason ?? runReason ?? listReason;

  return (
    <div role="toolbar" aria-label={MISSING_TAB_HEADING} className={BAR_CLASS}>
      {/* First in the bar, so the sort and facet controls that arrive with the list are added to
          its right and the box does not move under the reader's typing. A full row on a narrow
          bar, where sharing one would leave a box too small to type in. */}
      <div className="relative w-full min-w-0 sm:w-56">
        <Search aria-hidden className={SEARCH_ICON_CLASS} />
        <input
          type="text"
          aria-label={MISSING_SEARCH_PLACEHOLDER}
          value={text}
          placeholder={MISSING_SEARCH_PLACEHOLDER}
          onChange={(event) => {
            setText(event.target.value);
          }}
          className={SEARCH_INPUT_CLASS}
        />
      </div>

      <div className="mr-auto flex min-w-0 items-center gap-2 pr-2">
        {range === null || range.total === 0 || listIsIncomplete ? null : (
          // The range changes under a facet or a search without focus moving, so a live region
          // tells a screen-reader user what a sighted reader sees change.
          <span role="status" aria-live="polite" className="text-xs tabular-nums text-muted">
            {countLine(range.from, range.to, range.total, range.atCeiling)}
          </span>
        )}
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
        ? catalogue.facets.map((menu) => (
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
        <DisabledControl
          name={ACTION_REFRESH}
          glyph={RefreshGlyph}
          variant="plain"
          busy={read.reading}
          reason={read.reading ? MISSING_LIST_IS_BEING_READ : null}
          className={SEGMENT_ACTION_CLASS}
          onClick={onRefresh}
        />

        {/* A studio's and a performer's catalogue is bounded by the entity, so the server can walk
            it. A tag's spans the library and is unbounded, so the controls are absent rather than
            disabled: nothing the reader can do would make them available. */}
        {kind === "tag" ? null : (
          <>
            <DisabledControl
              name={MISSING_MONITOR_ALL}
              glyph={MonitorGlyph}
              variant="plain"
              reason={monitorAllReason}
              className={SEGMENT_ACTION_CLASS}
              onClick={() => {
                setConfirming("monitor");
              }}
            />
            <DisabledControl
              name={MISSING_UNMONITOR_ALL}
              glyph={UnmonitorGlyph}
              variant="plain"
              reason={monitorAllReason}
              className={SEGMENT_ACTION_CLASS}
              onClick={() => {
                setConfirming("unmonitor");
              }}
            />
          </>
        )}
      </div>

      {confirming === null || catalogue === undefined ? null : (
        <PortaledConfirm
          label={confirming === "monitor" ? MISSING_MONITOR_ALL : MISSING_UNMONITOR_ALL}
          message={
            confirming === "monitor"
              ? monitorMessage(catalogue, provider)
              : unmonitorAllConfirmation(catalogue.catalogueSize)
          }
          // Monitoring downloads each scene when an indexer offers it. Unmonitoring deletes nothing.
          destructive={confirming === "monitor"}
          onConfirm={() => {
            if (confirming === "monitor") onMonitorAll();
            else onUnmonitorAll();
            setConfirming(null);
          }}
          onCancel={() => {
            setConfirming(null);
          }}
        />
      )}
    </div>
  );
}

// The host's dialog keeps a line break, so the warning stands as its own paragraph.
function monitorMessage(catalogue: MissingPageView, provider: string): string {
  const { catalogueSize, unmatchedVideos } = catalogue;
  const marks = monitorAllConfirmation(catalogueSize);
  return unmatchedVideos === null
    ? marks
    : `${marks}\n\n${fillNames(canDownloadOwnedScenes(catalogueSize, unmatchedVideos), provider, "")}`;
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
