/**
 * The verbs over the selected scenes, which Cove's toolbar draws in its own selection bar.
 *
 * No control carries a border of its own: the host declares `border-border` twice and the later
 * `border` shorthand resets the colour.
 */
import { useState, type ReactNode } from "react";
import { HueText } from "@cove-extensions/ui-shared";

import type { MissingBulkVerb } from "../wire";
import { VERB_LABEL, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { missingSearchConfirmation, sceneMonitorConfirmation } from "./missingCopy";
import type { MissingRun } from "./missingRunLogic";

const VERB_BOX =
  "items-center gap-1 rounded px-2 py-0.5 text-xs aria-disabled:opacity-60 focus:outline-none focus:ring-2 focus:ring-accent";

// Cove's own bar tints the verbs that change an item in the accent, and the one that downloads cyan.
// The cyan is inherited from a wrapper, which follows a light theme where Cove's class does not.
const VERB_CLASS: Record<MissingBulkVerb, string> = {
  monitor: `${VERB_BOX} text-accent hover:text-accent-hover hover:bg-accent/10`,
  unmonitor: `${VERB_BOX} text-accent hover:text-accent-hover hover:bg-accent/10`,
  search: `${VERB_BOX} hover:bg-cyan-900/20`,
};

// The two verbs that download are confirmed first.
type Confirmed = Exclude<MissingBulkVerb, "unmonitor">;

const CONFIRMATION: Record<Confirmed, (count: number) => string> = {
  monitor: sceneMonitorConfirmation,
  search: missingSearchConfirmation,
};

export function MissingSelectionActions({
  selectedCount,
  running,
  onSend,
  setupReason,
}: Readonly<{
  selectedCount: number;
  /** The run this browser started and is still waiting on, which a second one would overlap. */
  running: MissingRun | null;
  /** Called once the reader has confirmed a verb that downloads. */
  onSend: (verb: MissingBulkVerb) => void;
  /** Why no verb can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
}>) {
  const reason = setupReason ?? (running === null ? null : WAITING_FOR_WHISPARR);
  // A run over the whole list was not started from this bar, so it spins no verb here.
  const spinning = running?.kind === "scenes" ? running.verb : null;
  const [confirming, setConfirming] = useState<Confirmed | null>(null);

  const verbControl = (verb: MissingBulkVerb, onPress: () => void): ReactNode => {
    const control = (
      <DisabledControl
        name={VERB_LABEL[verb]}
        variant="plain"
        glyph={VERB_GLYPH[verb]}
        busy={spinning === verb}
        reason={reason}
        className={VERB_CLASS[verb]}
        onClick={onPress}
      />
    );
    return verb === "search" ? <HueText hue="cyan">{control}</HueText> : control;
  };

  return (
    <>
      {verbControl("monitor", () => {
        setConfirming("monitor");
      })}
      {verbControl("unmonitor", () => {
        onSend("unmonitor");
      })}
      {verbControl("search", () => {
        setConfirming("search");
      })}
      {confirming === null ? null : (
        <PortaledConfirm
          label={VERB_LABEL[confirming]}
          message={CONFIRMATION[confirming](selectedCount)}
          destructive={false}
          onConfirm={() => {
            setConfirming(null);
            onSend(confirming);
          }}
          onCancel={() => {
            setConfirming(null);
          }}
        />
      )}
    </>
  );
}
