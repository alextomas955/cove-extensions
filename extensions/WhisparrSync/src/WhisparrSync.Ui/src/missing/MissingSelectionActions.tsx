import { useState, type ReactNode } from "react";
import { hueColor, useLightScheme } from "@cove-extensions/ui-shared";

import type { MissingBulkVerb } from "../wire";
import { VERB_LABEL, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import {
  missingExcludeConfirmation,
  missingSearchConfirmation,
  sceneMonitorConfirmation,
  scenesQuestionTitle,
} from "./missingCopy";
import type { MissingRun } from "./missingRun";

const VERB_BOX =
  "items-center gap-1 rounded px-2 py-0.5 text-xs aria-disabled:opacity-60 focus:outline-none focus:ring-2 focus:ring-accent";

const ACCENT_VERB = `${VERB_BOX} text-accent hover:text-accent-hover hover:bg-accent/10`;

// Cove's own bar tints the verbs that change an item in the accent, and the one that downloads
// cyan. The cyan is a style, which follows a light theme where Cove's class does not. A wrapper
// around the button would take it out of Cove's row, which sets the height of its own buttons.
const VERB_CLASS: Record<MissingBulkVerb, string> = {
  monitor: ACCENT_VERB,
  unmonitor: ACCENT_VERB,
  search: `${VERB_BOX} hover:bg-cyan-900/20`,
  exclude: ACCENT_VERB,
  removeExclusion: ACCENT_VERB,
};

// The two verbs that download are confirmed first, and so is the one that takes the scenes off the
// list.
type Confirmed = Exclude<MissingBulkVerb, "unmonitor" | "removeExclusion">;

const CONFIRMATION: Record<Confirmed, (count: number) => string> = {
  monitor: sceneMonitorConfirmation,
  search: missingSearchConfirmation,
  exclude: missingExcludeConfirmation,
};

export function MissingSelectionActions({
  selectedCount,
  running,
  onSend,
  downloadsPaused,
  onSearchPressed,
  showsExcluded,
  setupReason,
}: Readonly<{
  selectedCount: number;
  running: MissingRun | null;
  /** Called once the user has confirmed a verb that asks for it. */
  onSend: (verb: MissingBulkVerb) => void;
  /** A search then asks no question and is not sent. */
  downloadsPaused: boolean;
  onSearchPressed: () => void;
  /** Whether the list is the one of the excluded scenes. */
  showsExcluded: boolean;
  setupReason: string | null;
}>) {
  const reason = setupReason ?? (running === null ? null : WAITING_FOR_WHISPARR);
  // A run over the whole list was not started from this bar.
  const sent = running?.kind === "scenes" ? running.verb : null;
  const [confirming, setConfirming] = useState<Confirmed | null>(null);
  const light = useLightScheme();

  const search = () => {
    onSearchPressed();
    if (!downloadsPaused) setConfirming("search");
  };

  const verbControl = (verb: MissingBulkVerb, onPress: () => void): ReactNode => (
    <DisabledControl
      name={VERB_LABEL[verb]}
      variant="plain"
      glyph={VERB_GLYPH[verb]}
      busy={sent === verb}
      reason={reason}
      className={VERB_CLASS[verb]}
      style={verb === "search" ? { color: hueColor("cyan", light) } : undefined}
      onClick={onPress}
    />
  );

  if (showsExcluded) return verbControl("removeExclusion", () => onSend("removeExclusion"));

  return (
    <>
      {verbControl("monitor", () => setConfirming("monitor"))}
      {verbControl("search", search)}
      {verbControl("unmonitor", () => onSend("unmonitor"))}
      {verbControl("exclude", () => setConfirming("exclude"))}
      {confirming === null ? null : (
        <PortaledConfirm
          label={VERB_LABEL[confirming]}
          title={scenesQuestionTitle(confirming, selectedCount)}
          message={CONFIRMATION[confirming](selectedCount)}
          destructive={false}
          onConfirm={() => {
            setConfirming(null);
            onSend(confirming);
          }}
          onCancel={() => setConfirming(null)}
        />
      )}
    </>
  );
}
