/** Refresh and the two whole-list controls, which Cove's list page draws in its toolbar. */
import { useState, type Ref } from "react";

import {
  ACTION_REFRESH,
  MISSING_LIST_IS_BEING_READ,
  MISSING_MONITOR_ALL,
  MISSING_UNMONITOR_ALL,
  MONITOR_ALL_HAS_NOTHING_TO_MARK,
  MONITOR_ALL_LIST_NOT_READ,
  WAITING_FOR_WHISPARR,
  canDownloadOwnedScenes,
  monitorAllConfirmation,
  unmonitorAllConfirmation,
} from "../common/ui/copy";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import type { RowIcon } from "../common/ui/ChoiceOverlay";
import { DisabledControl } from "../common/ui/DisabledControl";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import type { MissingPageView, WhisparrEntityKind } from "../wire";
import { fillNames } from "./missingStatesLogic";

// The border and fill are their own layer, because Cove emits no class that takes a border away
// from the wider page: one box around each control on a phone, and one around all three above that.
const BOX_CLASS = "absolute inset-0 rounded-lg border border-border bg-card/70";

const ACTION_CLASS =
  "relative min-h-[2.375rem] items-center gap-1.5 whitespace-nowrap rounded-md px-2 text-sm text-secondary hover:bg-card hover:text-foreground focus:outline-none focus:ring-2 focus:ring-accent aria-disabled:opacity-60 sm:min-h-[1.875rem] sm:text-xs";

export function MissingListActions({
  refreshRef,
  onRefresh,
  onMonitorAll,
  onUnmonitorAll,
  kind,
  catalogue,
  pageIsOutgoing,
  provider,
  read,
  setupReason,
  runUnderWay,
}: Readonly<{
  refreshRef?: Ref<HTMLButtonElement>;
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
  /** The source the page was read from. */
  provider: string;
  read: AsyncRead;
  /** Why nothing can be marked while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  /** Whether a run this browser started is still going, so a second one would overlap it. */
  runUnderWay: boolean;
}>) {
  const [confirming, setConfirming] = useState<"monitor" | "unmonitor" | null>(null);

  const runReason = runUnderWay ? WAITING_FOR_WHISPARR : null;
  const monitorAllReason =
    setupReason ?? runReason ?? listReason(read, catalogue ?? null, pageIsOutgoing);
  // Dropped rather than hidden, so it does not come back by itself over the next list.
  if (confirming !== null && monitorAllReason !== null) setConfirming(null);

  return (
    <div className="relative flex flex-wrap items-center gap-2 p-0.5 sm:min-h-9">
      <span className={`${BOX_CLASS} hidden sm:block`} aria-hidden="true" />
      <ListAction
        ref={refreshRef}
        name={ACTION_REFRESH}
        glyph={VERB_GLYPH.refresh}
        busy={read.reading}
        reason={read.reading ? MISSING_LIST_IS_BEING_READ : null}
        onPress={onRefresh}
      />
      {/* A studio's and a performer's catalogue is bounded by the entity, so the server can walk
          it. A tag's spans the library and is unbounded, so the controls are absent rather than
          disabled: nothing the reader can do would make them available. */}
      {kind !== "tag" && (
        <>
          <ListAction
            name={MISSING_MONITOR_ALL}
            glyph={VERB_GLYPH.monitor}
            reason={monitorAllReason}
            onPress={() => {
              setConfirming("monitor");
            }}
          />
          <ListAction
            name={MISSING_UNMONITOR_ALL}
            glyph={VERB_GLYPH.unmonitor}
            reason={monitorAllReason}
            onPress={() => {
              setConfirming("unmonitor");
            }}
          />
        </>
      )}

      {confirming !== null && catalogue !== undefined && (
        <PortaledConfirm
          label={confirming === "monitor" ? MISSING_MONITOR_ALL : MISSING_UNMONITOR_ALL}
          message={
            confirming === "monitor"
              ? monitorMessage(catalogue, provider)
              : unmonitorAllConfirmation(catalogue.catalogueSize)
          }
          destructive={false}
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

/** Why the list on screen cannot be marked as a whole, or null where it can. */
function listReason(
  read: AsyncRead,
  catalogue: MissingPageView | null,
  pageIsOutgoing: boolean,
): string | null {
  if (read.failed && !read.hasContent) return MONITOR_ALL_LIST_NOT_READ;
  if (catalogue === null) return MISSING_LIST_IS_BEING_READ;
  // A refused read answers size 0 as well, so size alone cannot tell an empty list from an unread
  // one. Missing exclusions still leave a list to mark.
  if (catalogue.refusal !== "none" && catalogue.refusal !== "whisparrExclusionsNotRead") {
    return MONITOR_ALL_LIST_NOT_READ;
  }
  // A whole-list action covers the narrowing in the address, so the figure its confirmation states
  // has to come from that narrowing.
  if (pageIsOutgoing) return MISSING_LIST_IS_BEING_READ;
  return catalogue.catalogueSize === 0 ? MONITOR_ALL_HAS_NOTHING_TO_MARK : null;
}

function ListAction({
  ref,
  name,
  glyph,
  busy = false,
  reason,
  onPress,
}: Readonly<{
  ref?: Ref<HTMLButtonElement>;
  name: string;
  glyph: RowIcon;
  busy?: boolean;
  reason: string | null;
  onPress: () => void;
}>) {
  return (
    <div className="relative flex min-h-11 items-center sm:min-h-0">
      <span className={`${BOX_CLASS} sm:hidden`} aria-hidden="true" />
      <DisabledControl
        ref={ref}
        name={name}
        glyph={glyph}
        variant="plain"
        busy={busy}
        reason={reason}
        className={ACTION_CLASS}
        onClick={onPress}
      />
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
