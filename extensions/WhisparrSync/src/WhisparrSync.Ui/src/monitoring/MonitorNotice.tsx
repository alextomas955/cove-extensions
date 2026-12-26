/** What the last press came to, under the closed Whisparr button of a detail page. */
import { useEffect, type RefObject } from "react";

/** The surface an outcome is drawn on beneath the closed control, the same as the menu's own. */
export const NOTICE_SURFACE_CLASS =
  "rounded-lg border border-border bg-surface px-3 py-2 shadow-xl";

/**
 * Dismisses the notice that states `sentence` on a press or an Escape away from it and its control.
 *
 * In the capture phase, which the press or key that closed the menu has already passed, so the
 * notice that gesture moves beneath the control stays until the next one.
 */
export function useDismissal(
  sentence: string | null,
  notice: RefObject<HTMLElement | null>,
  trigger: RefObject<HTMLElement | null>,
  dismiss: (sentence: string) => void,
) {
  useEffect(() => {
    if (sentence === null) return;
    const onPointerDown = (event: PointerEvent) => {
      const target = event.target as Node;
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
