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
import { useEffect, useMemo, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { Spinner, StatusText } from "@cove-extensions/ui-shared";

import {
  SELECTION_MONITOR,
  SELECTION_SEARCH,
  SELECTION_UNMONITOR,
  WAITING_FOR_WHISPARR,
  missingSearchConfirmation,
  selectionCount,
} from "../common/ui/copy";
import { OFF_SCREEN } from "../common/ui/offScreen";
import { SettingsPathSentence } from "../common/ui/SettingsPathSentence";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { ConfirmDialog, useKeySequence } from "@cove/runtime/components";
import { selectionActionsFor, type SelectionOutcome } from "./missingSelectionLogic";

// Cove's own selection bar, to the class: one column on a narrow page and three where there is
// room, with the gestures in the middle one.
const BAR_CLASS =
  "mx-1 mt-1 grid grid-cols-1 items-center gap-2 rounded-lg border border-border bg-card/80 " +
  "px-3 py-1.5 sm:grid-cols-[1fr_auto_1fr]";

const COUNT_CLASS = "flex min-w-0 flex-wrap items-center gap-x-2 text-xs text-secondary";
const GESTURES_CLASS = "flex flex-wrap items-center justify-center gap-3";

const FOCUS_RING = "focus:outline-none focus:ring-2 focus:ring-accent";

// The glyphs the entity menu and the batch overlay already give these two verbs.
const MonitorGlyph = VERB_GLYPH.monitor;
const UnmonitorGlyph = VERB_GLYPH.unmonitor;
const SearchGlyph = VERB_GLYPH.search;

// The first gesture is tinted and the rest are not.
const LEADING_GESTURE_CLASS = `rounded text-xs text-accent hover:underline ${FOCUS_RING}`;
const GESTURE_CLASS = `rounded text-xs text-secondary hover:text-foreground ${FOCUS_RING}`;

// Green, as Cove tints the one action in its own bar that acts on the item rather than editing it.
// The gestures beside it stay plain text, so the verb is the only coloured control.
const VERB_CLASS =
  `flex items-center gap-1 rounded px-2 py-0.5 text-xs text-green-400 hover:text-green-300 ` +
  `hover:bg-green-900/20 disabled:opacity-60 ${FOCUS_RING}`;

type Verb = "monitor" | "unmonitor" | "search";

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
  onMonitorSelection: () => void;
  onUnmonitorSelection: () => void;
  /** Called once the reader has confirmed the search. */
  onSearchSelection: () => void;
  /** Why neither verb can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
}>) {
  const actions = selectionActionsFor(loadedPageIds, selected);
  // The press settles in milliseconds and the run it started goes on, so the controls wait on
  // the run: a bar that freed itself at the press would invite a second run over the same scenes.
  const inFlight = outcome.kind === "inFlight" || runUnderWay;
  const reason = setupReason ?? (inFlight ? WAITING_FOR_WHISPARR : null);

  const monitorRef = useRef<HTMLButtonElement>(null);
  const unmonitorRef = useRef<HTMLButtonElement>(null);
  const searchRef = useRef<HTMLButtonElement>(null);
  const pressed = useRef<Verb | null>(null);
  // Only the verb that was pressed spins. A run started from the toolbar spins none of them.
  const [spinning, setSpinning] = useState<Verb | null>(null);
  // Cleared as the run ends, while rendering, so the next run starts with no verb spinning.
  const [wasInFlight, setWasInFlight] = useState(inFlight);
  if (wasInFlight !== inFlight) {
    setWasInFlight(inFlight);
    if (!inFlight) setSpinning(null);
  }
  const [confirmingSearch, setConfirmingSearch] = useState(false);
  const spins = (verb: Verb) => inFlight && spinning === verb;
  const press = (verb: Verb) => {
    pressed.current = verb;
    setSpinning(verb);
  };

  // The browser blurs a control the moment it is disabled, so the press that starts a run takes
  // focus to the document body and nothing puts it back. A reader on the keyboard would have to
  // find the bar again to press a refused verb a second time.
  useEffect(() => {
    if (inFlight) return;

    const verbs = { monitor: monitorRef, unmonitor: unmonitorRef, search: searchRef };
    const control = pressed.current === null ? null : verbs[pressed.current].current;
    const wasPressed = pressed.current !== null;
    pressed.current = null;

    // Only where the press is what lost the focus. A reader who has moved on keeps where they are.
    if (!wasPressed || control === null) return;
    if (document.activeElement !== null && document.activeElement !== document.body) return;
    control.focus();
  }, [inFlight]);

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
            {/* The name leads and the reason follows it off screen, so a disabled control still
                announces why. */}
            <button
              type="button"
              ref={monitorRef}
              className={VERB_CLASS}
              title={reason ?? undefined}
              disabled={reason !== null}
              onClick={() => {
                press("monitor");
                onMonitorSelection();
              }}
            >
              {spins("monitor") ? (
                <Spinner className="h-3 w-3" />
              ) : (
                <MonitorGlyph className="h-3 w-3" />
              )}
              {SELECTION_MONITOR}
              {reason === null ? null : <span style={OFF_SCREEN}>{reason}</span>}
            </button>
            <button
              type="button"
              ref={unmonitorRef}
              className={VERB_CLASS}
              title={reason ?? undefined}
              disabled={reason !== null}
              onClick={() => {
                press("unmonitor");
                onUnmonitorSelection();
              }}
            >
              {spins("unmonitor") ? (
                <Spinner className="h-3 w-3" />
              ) : (
                <UnmonitorGlyph className="h-3 w-3" />
              )}
              {SELECTION_UNMONITOR}
              {reason === null ? null : <span style={OFF_SCREEN}>{reason}</span>}
            </button>
            <button
              type="button"
              ref={searchRef}
              className={VERB_CLASS}
              title={reason ?? undefined}
              disabled={reason !== null}
              onClick={() => {
                setConfirmingSearch(true);
              }}
            >
              {spins("search") ? (
                <Spinner className="h-3 w-3" />
              ) : (
                <SearchGlyph className="h-3 w-3" />
              )}
              {SELECTION_SEARCH}
              {reason === null ? null : <span style={OFF_SCREEN}>{reason}</span>}
            </button>
          </div>
          {/* The third column, which Cove's bar leaves empty so the gestures sit centred. */}
          <div className="hidden sm:block" aria-hidden="true" />
        </div>
      )}
      <p role="status" aria-live="polite" className="mt-1">
        {line === null ? null : (
          <StatusText kind="error">
            <SettingsPathSentence sentence={line} />
          </StatusText>
        )}
      </p>
      {/* Portaled to the document, so no ancestor of this tab becomes the containing block of a
          dialog that positions against the viewport. The host's red confirm button is kept: this
          is the verb that downloads. */}
      {!confirmingSearch
        ? null
        : createPortal(
            <ConfirmDialog
              open
              title={SELECTION_SEARCH}
              confirmLabel={SELECTION_SEARCH}
              message={missingSearchConfirmation(selected.size)}
              onConfirm={() => {
                setConfirmingSearch(false);
                press("search");
                onSearchSelection();
              }}
              onCancel={() => {
                setConfirmingSearch(false);
              }}
            />,
            document.body,
          )}
    </div>
  );
}
