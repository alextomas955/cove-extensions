import { useState, type Ref } from "react";

import { SETUP_IS_BEING_CHECKED, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import type { RowIcon } from "../common/ui/ChoiceOverlay";
import { DisabledControl } from "../common/ui/DisabledControl";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import type { MissingPageView } from "../wire";
import {
  ACTION_REFRESH,
  MISSING_LIST_IS_BEING_READ,
  MISSING_MONITOR_ALL,
  MISSING_UNMONITOR_ALL,
  MONITOR_ALL_HAS_NOTHING_TO_MARK,
  MONITOR_ALL_LIST_NOT_READ,
  canDownloadOwnedScenes,
  monitorAllConfirmation,
  scenesQuestionTitle,
  unmonitorAllConfirmation,
} from "./missingCopy";
import type { MarkAllVerb, MissingRun } from "./missingRun";
import type { PageRead } from "./useMissingPage";

// The border and fill are their own layer, because Cove emits no class that takes a border away on
// a wider page: one box around each control on a phone, and one around all three above that.
const BOX_CLASS = "absolute inset-0 rounded-lg border border-border bg-card/70";

const ACTION_CLASS =
  "relative min-h-[2.375rem] items-center gap-1.5 whitespace-nowrap rounded-md px-2 text-sm text-secondary hover:bg-card hover:text-foreground focus:outline-none focus:ring-2 focus:ring-accent aria-disabled:opacity-60 sm:min-h-[1.875rem] sm:text-xs";

export function MissingListActions({
  refreshRef,
  onRefresh,
  onMarkAll,
  list,
  provider,
  showsExcluded,
  checkingSetup,
  setupReason,
  running,
}: Readonly<{
  refreshRef: Ref<HTMLButtonElement>;
  onRefresh: () => void;
  /** Called once the user has confirmed. */
  onMarkAll: (verb: MarkAllVerb) => void;
  list: Pick<PageRead, "read" | "page" | "pageIsOutgoing">;
  provider: string;
  /** Whether the list is the one of the excluded scenes, where only Refresh applies. */
  showsExcluded: boolean;
  checkingSetup: boolean;
  setupReason: string | null;
  running: MissingRun | null;
}>) {
  const [confirming, setConfirming] = useState<MarkAllVerb | null>(null);
  const { read, page } = list;

  const runReason = running === null ? null : WAITING_FOR_WHISPARR;
  const monitorAllReason = setupReason ?? runReason ?? listReason(list);
  const checkingReason = checkingSetup ? SETUP_IS_BEING_CHECKED : null;
  const allMonitored =
    page !== null && page.catalogueSize > 0 && page.monitoredCount === page.catalogueSize;
  const offered = { monitor: !showsExcluded && !allMonitored, unmonitor: !showsExcluded };
  // Dropped rather than hidden, so it does not come back by itself over the next list.
  if (confirming !== null && (monitorAllReason !== null || !offered[confirming])) {
    setConfirming(null);
  }

  return (
    <div className="relative flex flex-wrap items-center gap-2 p-0.5 sm:min-h-9">
      <span className={`${BOX_CLASS} hidden sm:block`} aria-hidden="true" />
      <ListAction
        ref={refreshRef}
        name={ACTION_REFRESH}
        glyph={VERB_GLYPH.refresh}
        busy={read.reading || checkingSetup}
        reason={read.reading ? MISSING_LIST_IS_BEING_READ : checkingReason}
        onPress={onRefresh}
      />
      {offered.monitor && (
        <ListAction
          name={MISSING_MONITOR_ALL}
          glyph={VERB_GLYPH.monitor}
          reason={monitorAllReason}
          onPress={() => setConfirming("monitor")}
        />
      )}
      {offered.unmonitor && (
        <ListAction
          name={MISSING_UNMONITOR_ALL}
          glyph={VERB_GLYPH.unmonitor}
          reason={monitorAllReason}
          onPress={() => setConfirming("unmonitor")}
        />
      )}

      {confirming !== null && page !== null && (
        <PortaledConfirm
          label={confirming === "monitor" ? MISSING_MONITOR_ALL : MISSING_UNMONITOR_ALL}
          title={scenesQuestionTitle(confirming, page.catalogueSize)}
          message={
            confirming === "monitor"
              ? monitorMessage(page, provider)
              : unmonitorAllConfirmation(page.catalogueSize)
          }
          destructive={false}
          onConfirm={() => {
            onMarkAll(confirming);
            setConfirming(null);
          }}
          onCancel={() => setConfirming(null)}
        />
      )}
    </div>
  );
}

function listReason({
  read,
  page,
  pageIsOutgoing,
}: Pick<PageRead, "read" | "page" | "pageIsOutgoing">): string | null {
  if (read.failed && !read.hasContent) return MONITOR_ALL_LIST_NOT_READ;
  if (page === null) return MISSING_LIST_IS_BEING_READ;
  // A refused read answers size 0 as well. Missing exclusions still leave a list to mark.
  if (page.refusal !== "none" && page.refusal !== "whisparrExclusionsNotRead") {
    return MONITOR_ALL_LIST_NOT_READ;
  }
  // The confirmation has to state the figure of the list the action covers.
  if (pageIsOutgoing) return MISSING_LIST_IS_BEING_READ;
  return page.catalogueSize === 0 ? MONITOR_ALL_HAS_NOTHING_TO_MARK : null;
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

// Cove's dialog keeps a line break.
function monitorMessage(
  { catalogueSize, unmatchedVideos }: MissingPageView,
  provider: string,
): string {
  const marks = monitorAllConfirmation(catalogueSize);
  return unmatchedVideos === null
    ? marks
    : `${marks}\n\n${canDownloadOwnedScenes(catalogueSize, unmatchedVideos, provider)}`;
}
