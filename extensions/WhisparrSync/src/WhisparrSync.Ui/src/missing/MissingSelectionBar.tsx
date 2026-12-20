/**
 * The bar above the grid while scenes are ticked.
 *
 * Laid out as Cove's own list selection bar: the count on the left, the gestures centred, the verbs
 * beside them. The two bars sit on the same page one tab apart, so a reader meets one shape.
 *
 * Mounted whether or not anything is ticked, because the three key sequences are registered here.
 *
 * No control carries a border of its own: the host declares `border-border` twice and the later
 * `border` shorthand resets the colour.
 */
import { useMemo, useState, type ReactNode } from "react";
import { HueText } from "@cove-extensions/ui-shared";
import {
  missingSearchConfirmation,
  sceneMonitorConfirmation,
  selectionCount,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { useKeySequence } from "@cove/runtime/components";
import { selectionActionsFor, type SelectionOutcome } from "./missingSelectionLogic";

// Cove's own selection bar, to the class: one column on a narrow page and three where there is
// room, with the gestures in the middle one.
const BAR_CLASS =
  "mx-1 mt-1 grid grid-cols-1 items-center gap-2 rounded-lg border border-border bg-card/80 " +
  "px-3 py-1.5 sm:grid-cols-[1fr_auto_1fr]";

const COUNT_CLASS = "flex min-w-0 flex-wrap items-center gap-x-2 text-xs text-secondary";
const GESTURES_CLASS = "flex flex-wrap items-center justify-center gap-3";

const FOCUS_RING = "focus:outline-none focus:ring-2 focus:ring-accent";

// The first gesture is tinted and the rest are not.
const LEADING_GESTURE_CLASS = `rounded text-xs text-accent hover:underline ${FOCUS_RING}`;
const GESTURE_CLASS = `rounded text-xs text-secondary hover:text-foreground ${FOCUS_RING}`;

const VERB_BOX = `items-center gap-1 rounded px-2 py-0.5 text-xs aria-disabled:opacity-60 ${FOCUS_RING}`;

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

export function MissingSelectionBar({
  loadedPageIds,
  selected,
  outcome,
  line,
  runUnderWay,
  onSelect,
  onMonitorSelection,
  onUnmonitorSelection,
  onSearchSelection,
  setupReason,
  coveLinks,
}: Readonly<{
  /** The scenes on screen, in the order they are drawn. */
  loadedPageIds: readonly string[];
  selected: ReadonlySet<string>;
  outcome: SelectionOutcome;
  /** Why the last press started nothing, or what the last run left unchanged, or null. */
  line: string | null;
  /** Whether a run this browser started is still going. */
  runUnderWay: boolean;
  /** The ids are always a subset of the loaded page. */
  onSelect: (ids: readonly string[]) => void;
  /** Called once the reader has confirmed the monitor. */
  onMonitorSelection: () => void;
  onUnmonitorSelection: () => void;
  /** Called once the reader has confirmed the search. */
  onSearchSelection: () => void;
  /** Why no verb can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
}>) {
  const actions = selectionActionsFor(loadedPageIds, selected);
  // The press settles in milliseconds and the run it started goes on, so the controls wait on
  // the run: a bar that freed itself at the press would invite a second run over the same scenes.
  const inFlight = outcome.kind === "inFlight" || runUnderWay;
  const reason = setupReason ?? (inFlight ? WAITING_FOR_WHISPARR : null);

  // Only the verb that was pressed spins. A run started from the toolbar spins none of them.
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
    if (verb === "monitor") onMonitorSelection();
    else if (verb === "unmonitor") onUnmonitorSelection();
    else onSearchSelection();
  };

  const bindings = useMemo(
    () =>
      actions.map((action) => ({
        id: action.shortcutId,
        keys: action.keys,
        surface: "list" as const,
        action: () => {
          onSelect(action.resulting);
        },
      })),
    [actions, onSelect],
  );
  useKeySequence(bindings);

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
    <div className="mb-3">
      {selected.size === 0 ? null : (
        <div className={BAR_CLASS}>
          <div className={COUNT_CLASS}>
            <span>{selectionCount(selected.size)}</span>
          </div>
          <div className={GESTURES_CLASS}>
            {actions.map((action, index) => (
              <button
                key={action.key}
                type="button"
                className={index === 0 ? LEADING_GESTURE_CLASS : GESTURE_CLASS}
                onClick={() => {
                  onSelect(action.resulting);
                }}
              >
                {action.label}
              </button>
            ))}
            {verbControl("monitor", () => {
              setConfirming("monitor");
            })}
            {verbControl("unmonitor", () => {
              send("unmonitor");
            })}
            {verbControl("search", () => {
              setConfirming("search");
            })}
          </div>
          {/* The third column, which Cove's bar leaves empty so the gestures sit centred. */}
          <div className="hidden sm:block" aria-hidden="true" />
        </div>
      )}
      <OutcomeLine kind="error" sentence={line} coveLinks={coveLinks} className="mt-1" />
      {confirming === null ? null : (
        <PortaledConfirm
          label={VERB_LABEL[confirming]}
          message={CONFIRMATION[confirming](selected.size)}
          destructive
          onConfirm={() => {
            setConfirming(null);
            send(confirming);
          }}
          onCancel={() => {
            setConfirming(null);
          }}
        />
      )}
    </div>
  );
}
