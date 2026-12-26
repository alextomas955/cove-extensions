/** What the last press came to, under the closed Whisparr button of a detail page. */
import { useEffect, useRef, type RefObject } from "react";
import { createPortal } from "react-dom";

import { MarkedLine } from "../common/ui/MarkedLine";
import type { Outcome } from "../common/ui/OutcomeLine";
import { useAnchoredTo } from "../common/ui/useAnchoredTo";

/** The surface an outcome is drawn on beneath the closed control, the same as the menu's own. */
const NOTICE_SURFACE_CLASS = "rounded-lg border border-border bg-surface px-3 py-2 shadow-xl";

/**
 * Dismisses the notice that states `sentence` on a press or an Escape away from it and its control.
 *
 * In the capture phase, which the press or key that closed the menu has already passed, so the
 * notice that gesture moves beneath the control stays until the next one.
 */
function useDismissal(
  sentence: string | null,
  notice: RefObject<HTMLElement | null>,
  trigger: RefObject<HTMLElement | null>,
  dismiss: (sentence: string) => void,
) {
  useEffect(() => {
    if (sentence === null) return;
    const onPointerDown = (event: PointerEvent) => {
      const { target } = event;
      if (!(target instanceof Node)) return;
      if (notice.current?.contains(target) || trigger.current?.contains(target)) return;
      dismiss(sentence);
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") dismiss(sentence);
    };
    document.addEventListener("pointerdown", onPointerDown, true);
    document.addEventListener("keydown", onKeyDown, true);
    return () => {
      document.removeEventListener("pointerdown", onPointerDown, true);
      document.removeEventListener("keydown", onKeyDown, true);
    };
  }, [sentence, notice, trigger, dismiss]);
}

/**
 * Beneath the control rather than in place of it: the control reports what the entity is and this
 * reports what the last gesture did. Portaled for the reason the menu is, since `z-50` does not
 * escape the clipping hero.
 */
export function MonitorNotice({
  outcome,
  coveLinks,
  trigger,
  onDismiss,
}: Readonly<{
  /** Null when there is nothing to say, and while the open menu says it. */
  outcome: Outcome | null;
  coveLinks: boolean;
  trigger: RefObject<HTMLElement | null>;
  onDismiss: (sentence: string) => void;
}>) {
  const notice = useRef<HTMLDivElement>(null);
  const sentence = outcome?.sentence ?? null;
  const placement = useAnchoredTo(trigger, notice, sentence);
  useDismissal(sentence, notice, trigger, onDismiss);

  return createPortal(
    <div ref={notice} style={placement.at} className="fixed z-50 w-72">
      <p
        role="status"
        aria-live="polite"
        className={outcome === null ? undefined : NOTICE_SURFACE_CLASS}
      >
        {outcome !== null && <MarkedLine {...outcome} coveLinks={coveLinks} />}
      </p>
    </div>,
    document.body,
  );
}
