/**
 * The verbs over the selected scenes, which Cove's toolbar draws in its own selection bar.
 *
 * No control carries a border of its own: the host declares `border-border` twice and the later
 * `border` shorthand resets the colour.
 */
import { useState, type ReactNode } from "react";
import { HueText } from "@cove-extensions/ui-shared";

import {
  missingSearchConfirmation,
  sceneMonitorConfirmation,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import type { SelectionOutcome } from "./missingSelectionLogic";

const VERB_BOX =
  "items-center gap-1 rounded px-2 py-0.5 text-xs aria-disabled:opacity-60 focus:outline-none focus:ring-2 focus:ring-accent";

type Verb = "monitor" | "unmonitor" | "search";

// Cove's own bar tints the verbs that change an item in the accent, and the one that downloads cyan.
// The cyan is inherited from a wrapper, which follows a light theme where Cove's class does not.
const VERB_CLASS: Record<Verb, string> = {
  monitor: `${VERB_BOX} text-accent hover:text-accent-hover hover:bg-accent/10`,
  unmonitor: `${VERB_BOX} text-accent hover:text-accent-hover hover:bg-accent/10`,
  search: `${VERB_BOX} hover:bg-cyan-900/20`,
};

// The two verbs that download are confirmed first.
type Confirmed = "monitor" | "search";

const CONFIRMATION: Record<Confirmed, (count: number) => string> = {
  monitor: sceneMonitorConfirmation,
  search: missingSearchConfirmation,
};

export function MissingSelectionActions({
  selectedCount,
  outcome,
  runUnderWay,
  onSend,
  setupReason,
}: Readonly<{
  selectedCount: number;
  outcome: SelectionOutcome;
  /** Whether a run this browser started is still going. */
  runUnderWay: boolean;
  /** Called once the reader has confirmed a verb that downloads. */
  onSend: (verb: Verb) => void;
  /** Why no verb can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
}>) {
  // The press settles in milliseconds and the run it started goes on, so the controls wait on
  // the run: a bar that freed itself at the press would invite a second run over the same scenes.
  const inFlight = outcome.kind === "inFlight" || runUnderWay;
  const reason = setupReason ?? (inFlight ? WAITING_FOR_WHISPARR : null);

  // Only the verb that was pressed spins. A run over the whole list spins none of them.
  const [spinning, setSpinning] = useState<Verb | null>(null);
  // Cleared as the run ends, while rendering, so the next run starts with no verb spinning.
  const [wasInFlight, setWasInFlight] = useState(inFlight);
  if (wasInFlight !== inFlight) {
    setWasInFlight(inFlight);
    if (!inFlight) setSpinning(null);
  }
  const [confirming, setConfirming] = useState<Confirmed | null>(null);

  const send = (verb: Verb) => {
    setSpinning(verb);
    onSend(verb);
  };

  const verbControl = (verb: Verb, onPress: () => void): ReactNode => {
    const control = (
      <DisabledControl
        name={VERB_LABEL[verb]}
        variant="plain"
        glyph={VERB_GLYPH[verb]}
        busy={inFlight && spinning === verb}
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
        send("unmonitor");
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
            send(confirming);
          }}
          onCancel={() => {
            setConfirming(null);
          }}
        />
      )}
    </>
  );
}
