/**
 * The panel a selection's handler opens: one row per thing it can do, and a way out that sends
 * nothing.
 *
 * A selection-bar handler mounts it imperatively, because it has no tree to render into and no
 * control to open the panel beside, so the panel is centred against the viewport. A caller with a
 * control passes where that control is, and the panel opens beside it.
 */
import { useLayoutEffect, useRef, useState, type CSSProperties, type ReactNode } from "react";
import { X } from "lucide-react";
import { useOverlayKeys } from "@cove-extensions/ui-shared";

import { SettingsPathSentence } from "./SettingsPathSentence";
import { WhisparrLogo } from "./WhisparrLogo";

export type RowIcon = (props: Readonly<{ className?: string }>) => ReactNode;

export interface ChoiceRow {
  readonly key: string;
  readonly label: string;
  readonly icon: RowIcon;
  /** What the row does that its name does not say, or null where the name says it all. */
  readonly detail?: string | null;
}

/**
 * The panel's width in pixels, applied inline like the placement below. The host's Tailwind JIT
 * never scans this bundle, so a width class it does not already emit would not render.
 */
const PANEL_WIDTH = 288;

/** The host's own gap between a control and the panel it opens. */
const OFFSET = 4;

/** The host's own margin between a panel and the viewport edge. */
const GUTTER = 8;

const CENTRED: CSSProperties = { top: "20vh", left: "50%", transform: "translateX(-50%)" };

function roomBelow(anchor: DOMRect): number {
  return window.innerHeight - anchor.bottom - OFFSET - GUTTER;
}

function roomAbove(anchor: DOMRect): number {
  return anchor.top - OFFSET - GUTTER;
}

// Centred on the control, and kept inside the viewport. A panel taller than its room scrolls.
function besideAnchor(anchor: DOMRect, above: boolean): CSSProperties {
  const centred = anchor.left + (anchor.width - PANEL_WIDTH) / 2;
  const left = Math.max(GUTTER, Math.min(centred, window.innerWidth - PANEL_WIDTH - GUTTER));
  return above
    ? {
        bottom: window.innerHeight - anchor.top + OFFSET,
        left,
        maxHeight: roomAbove(anchor),
        overflowY: "auto",
      }
    : { top: anchor.bottom + OFFSET, left, maxHeight: roomBelow(anchor), overflowY: "auto" };
}

const ROW_CLASS =
  "flex w-full items-center gap-2 rounded-md px-3 py-2 text-left text-sm text-foreground transition-colors hover:bg-card focus:bg-card focus:outline-none";

export function ChoiceOverlay<TRow extends ChoiceRow>({
  header,
  reason,
  rows,
  cancelLabel,
  closeLabel,
  onChoose,
  anchor,
}: Readonly<{
  /** What heads the panel, and the name it announces. */
  header: string;
  /** Why nothing is offered, or null when something is. */
  reason: string | null;
  rows: readonly TRow[];
  cancelLabel: string;
  /** Used in place of the cancel label when there are no rows. */
  closeLabel: string;
  /** Called with the chosen row, or null when the reader leaves without choosing. */
  onChoose: (row: TRow | null) => void;
  /** Where the control that opened the panel is. Omit to centre the panel. */
  anchor?: DOMRect;
}>) {
  const panel = useRef<HTMLDivElement>(null);
  const [above, setAbove] = useState(false);

  // Measured before paint: the panel opens below the control unless its rows need more room than
  // there is below and there is more above.
  useLayoutEffect(() => {
    if (anchor === undefined || panel.current === null) return;
    const needed = panel.current.scrollHeight;
    setAbove(needed > roomBelow(anchor) && roomAbove(anchor) > roomBelow(anchor));
  }, [anchor]);

  useOverlayKeys(panel, {
    onClose: () => {
      onChoose(null);
    },
    nav: "menu",
  });

  return (
    <div
      ref={panel}
      role="menu"
      aria-label={header}
      style={{
        position: "fixed",
        ...(anchor === undefined ? CENTRED : besideAnchor(anchor, above)),
        width: PANEL_WIDTH,
        zIndex: 60,
      }}
      className="flex flex-col gap-1 rounded-lg border border-border bg-background p-1 shadow-lg"
    >
      <div className="flex items-center gap-2 px-3 py-2">
        <WhisparrLogo className="h-4 w-4 text-secondary" />
        <span className="text-xs font-semibold uppercase tracking-wide text-secondary">
          {header}
        </span>
      </div>

      {reason === null ? null : (
        <p className="px-3 py-2 text-xs text-secondary">
          <SettingsPathSentence
            sentence={reason}
            onFollow={() => {
              onChoose(null);
            }}
          />
        </p>
      )}

      {rows.map((row) => (
        <button
          key={row.key}
          type="button"
          role="menuitem"
          onClick={() => {
            onChoose(row);
          }}
          className={ROW_CLASS}
        >
          <row.icon className="h-4 w-4 text-secondary" />
          <span className="flex flex-1 flex-col">
            <span>{row.label}</span>
            {row.detail === null || row.detail === undefined ? null : (
              <span className="text-xs text-secondary">{row.detail}</span>
            )}
          </span>
        </button>
      ))}

      {/* A menu role admits menu children only, so the way out carries one and the arrow keys
          reach it. */}
      <button
        type="button"
        role="menuitem"
        onClick={() => {
          onChoose(null);
        }}
        className={ROW_CLASS}
      >
        <X className="h-4 w-4 text-secondary" />
        <span className="flex-1">{rows.length === 0 ? closeLabel : cancelLabel}</span>
      </button>
    </div>
  );
}
