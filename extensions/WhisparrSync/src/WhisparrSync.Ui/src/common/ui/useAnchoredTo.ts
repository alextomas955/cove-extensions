/**
 * Where to put an overlay, given the control it belongs to, and how much room there is for it.
 *
 * Fixed and portaled to the document rather than laid out beside the control, because the host
 * clips its entity hero: the action row sits inside a container carrying `overflow-hidden`, and
 * `z-50` does not escape one. A panel in the flow there is cut off at the hero's edge with no
 * error.
 *
 * The overlay opens below the control, and above it only where its content needs more room than
 * there is below and there is more room above. The offset and the gutter are the host's own
 * numbers, so the panels line up with its own.
 */
import { useLayoutEffect, useState, type CSSProperties, type RefObject } from "react";

/** The host's own gap between a control and the panel it opens. */
const OFFSET = 4;

/** The host's own margin between a panel and the viewport edge. */
const GUTTER = 8;

/**
 * The width every overlay placed here draws at, applied inline. Anchored by its right edge, a panel
 * wider than the room left of that edge would start off screen on a narrow viewport.
 */
export const PANEL_WIDTH = 288;

// The least room an overlay is ever given, whatever the measurement says. A room near zero leaves
// a part that may not shrink taking all of it. This is enough for the longest outcome sentence and
// a row or two, which then scroll.
const MIN_ROOM = 160;

// With no control to open beside, the overlay sits high in the middle of the viewport.
const CENTRED: CSSProperties = { top: "20vh", left: "50%", transform: "translateX(-50%)" };

/**
 * The control an overlay belongs to, which the overlay follows through a scroll or a resize: a ref
 * to it, or the element that was pressed.
 */
export type Anchor = RefObject<HTMLElement | null> | HTMLElement;

export interface AnchoredPlacement {
  /** The style placing the overlay beside its control. */
  readonly at: CSSProperties;
  /**
   * The room between the overlay's own edge and the viewport's gutter on the side it opens to, or
   * null where there is no control or it has not been measured.
   *
   * Never below `MIN_ROOM`. A window too short for that gets an overlay partly past the fold, which
   * is chosen over one bounded to a height nothing can be read in.
   */
  readonly availableHeight: number | null;
}

function rectOf(anchor: Anchor): DOMRect | null {
  const control = "current" in anchor ? anchor.current : anchor;
  return control?.getBoundingClientRect() ?? null;
}

/**
 * @param anchor the control the overlay belongs to, or undefined to centre the overlay
 * @param overlayRef the overlay itself, whose content height decides which side it opens to
 * @param content what an overlay that stays mounted between uses states, so it is placed again when
 * that changes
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
    // Capture, so the overlay follows a scroll of any container between it and the document rather
    // than only of the document itself.
    window.addEventListener("scroll", place, true);
    return () => {
      window.removeEventListener("resize", place);
      window.removeEventListener("scroll", place, true);
    };
  }, [anchor, overlayRef, content]);

  return placement;
}
