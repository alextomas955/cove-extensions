/**
 * Places an overlay beside its control. Fixed and portaled to the document, because Cove's entity
 * hero carries `overflow-hidden` and `z-50` does not escape it.
 *
 * The overlay opens below the control, and above it only where it does not fit below and there is
 * more room above.
 */
import { useLayoutEffect, useState, type CSSProperties, type RefObject } from "react";

/** Cove's own gap between a control and the panel it opens. */
const OFFSET = 4;

/** Cove's own margin between a panel and the viewport edge. */
const GUTTER = 8;

/**
 * Applied inline. Anchored by its right edge, a panel wider than the room left of that edge would
 * start off screen on a narrow viewport.
 */
export const PANEL_WIDTH = 288;

// Enough for the longest outcome sentence and a row or two, which then scroll.
const MIN_ROOM = 160;

const CENTRED: CSSProperties = { top: "20vh", left: "50%", transform: "translateX(-50%)" };

/** A ref to the control, or the element that was pressed. */
export type Anchor = RefObject<HTMLElement | null> | HTMLElement;

export interface AnchoredPlacement {
  readonly at: CSSProperties;
  /**
   * The room up to the viewport's gutter on the side the overlay opens to, or null where there is
   * no control or it has not been measured. Never below `MIN_ROOM`, so on a very short window the
   * overlay runs past the fold.
   */
  readonly availableHeight: number | null;
}

function rectOf(anchor: Anchor): DOMRect | null {
  const control = "current" in anchor ? anchor.current : anchor;
  return control?.getBoundingClientRect() ?? null;
}

/**
 * @param anchor undefined centres the overlay
 * @param overlayRef the overlay, whose content height decides which side it opens to
 * @param content what the overlay states, so it is placed again when that changes
 */
export function useAnchoredTo(
  anchor: Anchor | undefined,
  overlayRef: RefObject<HTMLElement | null>,
  content: string | null = null,
): AnchoredPlacement {
  const [placement, setPlacement] = useState<AnchoredPlacement>(
    anchor === undefined
      ? { at: CENTRED, availableHeight: null }
      : { at: { top: 0, right: 0 }, availableHeight: null },
  );

  useLayoutEffect(() => {
    if (anchor === undefined) return;

    const place = () => {
      const rect = rectOf(anchor);
      if (rect === null) return;
      const roomBelow = window.innerHeight - rect.bottom - OFFSET - GUTTER;
      // A narrower window can move the control below the fold. The overlay then stays at the bottom of
      // the window.
      const bottom = Math.max(GUTTER, window.innerHeight - rect.top + OFFSET);
      const roomAbove = window.innerHeight - bottom - GUTTER;
      const needed = overlayRef.current?.scrollHeight ?? 0;
      const above = needed > roomBelow && roomAbove > roomBelow;
      const right = Math.min(
        Math.max(GUTTER, window.innerWidth - rect.right),
        window.innerWidth - GUTTER - PANEL_WIDTH,
      );
      setPlacement(
        above
          ? {
              at: { bottom, right },
              availableHeight: Math.max(MIN_ROOM, roomAbove),
            }
          : {
              at: { top: rect.bottom + OFFSET, right },
              availableHeight: Math.max(MIN_ROOM, roomBelow),
            },
      );
    };

    place();
    window.addEventListener("resize", place);
    // Capture, so the overlay follows a scroll of any container.
    window.addEventListener("scroll", place, true);
    return () => {
      window.removeEventListener("resize", place);
      window.removeEventListener("scroll", place, true);
    };
  }, [anchor, overlayRef, content]);

  return placement;
}
