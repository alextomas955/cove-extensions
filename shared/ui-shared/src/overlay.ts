/**
 * Not a native `<dialog>`: `showModal()` makes the rest of Cove's page inert and draws over Cove's
 * toasts, and the browser can close it on Escape although `enabled` is false.
 */
import { useEffect, useLayoutEffect, useRef } from "react";
import type { ReactElement, RefObject } from "react";
import { createRoot } from "react-dom/client";

const FOCUSABLE =
  'a[href], button:not([disabled]), textarea:not([disabled]), input:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])';

const DEFAULT_MENU_ITEM_SELECTOR = '[role^="menuitem"]';

/**
 * A disabled button ignores `focus()`, which would hold the arrow keys on that row. An
 * `aria-disabled` row stays in, so that a screen reader reaches it and reads why it is unavailable.
 */
function focusableMenuItems(root: HTMLElement | null, selector: string): HTMLElement[] {
  return Array.from(root?.querySelectorAll<HTMLElement>(selector) ?? []).filter(
    (item) => !item.hasAttribute("disabled"),
  );
}

export interface OverlayKeysOptions {
  onClose: () => void;
  /**
   * `menu`: the arrow keys move between the rows that match `itemSelector`. The rows are one Tab
   * stop, and any other control in the ref is another. Tab past the last stop closes the menu.
   * Escape is taken in the capture phase and stopped, so nothing else on the page sees it.
   *
   * `dialog`: Tab stays inside. Escape is taken in the bubble phase and marked with
   * `preventDefault`, which only a handler that reads the mark respects. Cove's entity edit modal
   * and video queue do not read it, so one Escape closes them together with a dialog over them.
   */
  nav: "menu" | "dialog";
  /**
   * For a menu. The default is a prefix, so it also matches `menuitemcheckbox` and `menuitemradio`.
   */
  itemSelector?: string;
  /** Defaults to true. */
  closeOnOutsideClick?: boolean;
  /** Do not count as outside, such as the menu's own trigger. */
  excludeRefs?: readonly RefObject<HTMLElement | null>[];
  /** False stops Escape and an outside click, and keeps the Tab trap. */
  enabled?: boolean;
  /** Defaults to true for a dialog. */
  restoreFocus?: boolean;
}

export function useOverlayKeys(
  ref: RefObject<HTMLElement | null>,
  options: OverlayKeysOptions,
): void {
  const {
    nav,
    itemSelector = DEFAULT_MENU_ITEM_SELECTOR,
    closeOnOutsideClick = true,
    restoreFocus = nav === "dialog",
  } = options;

  // Read through a ref, so the listeners below never re-attach. The write is a layout effect,
  // because a passive one can run after the next key press, which would then read the old
  // `enabled`.
  const optsRef = useRef(options);
  useLayoutEffect(() => {
    optsRef.current = options;
  });

  // Once per open: a second run would take the focus back while the user works.
  useLayoutEffect(() => {
    const opener = restoreFocus ? (document.activeElement as HTMLElement | null) : null;
    if (nav === "menu") {
      focusableMenuItems(ref.current, itemSelector).at(0)?.focus();
    } else {
      ref.current?.querySelector<HTMLElement>(FOCUSABLE)?.focus();
    }
    return () => {
      opener?.focus();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    const capture = nav === "menu";

    function menuItems(): HTMLElement[] {
      return focusableMenuItems(ref.current, itemSelector);
    }

    function closeOnEscape(e: KeyboardEvent) {
      if (optsRef.current.enabled === false) return;
      if (nav === "menu") e.stopPropagation();
      else {
        // A control inside may have used this Escape already, as a combobox does to close its list.
        // Menu mode runs in the capture phase, before any of them.
        if (e.defaultPrevented) return;
        e.preventDefault();
      }
      optsRef.current.onClose();
    }

    function moveMenuFocus(e: KeyboardEvent) {
      if (e.key !== "ArrowDown" && e.key !== "ArrowUp") return;
      e.preventDefault();
      const list = menuItems();
      // Every row is disabled while an action runs.
      if (list.length === 0) return;
      const down = e.key === "ArrowDown";
      const current = list.indexOf(document.activeElement as HTMLElement);
      // -1 is the state after an action: its row was disabled while it ran, which moved the focus
      // off the list. Down then enters at the first row and Up at the last.
      const entering = down ? 0 : list.length - 1;
      const step = down ? 1 : list.length - 1;
      const next = current < 0 ? entering : (current + step) % list.length;
      list[next]?.focus();
    }

    function trapTab(e: KeyboardEvent) {
      const panel = ref.current;
      if (!panel) return;
      const items = Array.from(panel.querySelectorAll<HTMLElement>(FOCUSABLE));
      const firstEl = items.at(0);
      const lastEl = items.at(-1);
      if (!firstEl || !lastEl) return;
      const active = document.activeElement;
      // A control that is disabled while it has the focus loses it to the page body, and the
      // browser's own Tab from there can leave the dialog.
      const outside = !panel.contains(active);
      if (e.shiftKey && (outside || active === firstEl)) {
        e.preventDefault();
        lastEl.focus();
      } else if (!e.shiftKey && (outside || active === lastEl)) {
        e.preventDefault();
        firstEl.focus();
      }
    }

    // Undefined when the menu has no stop left on that side.
    function nextTabStop(back: boolean): HTMLElement | undefined {
      const rows = menuItems();
      const active = document.activeElement as HTMLElement;
      const row = rows.includes(active) ? active : rows.at(0);
      const stops = Array.from(ref.current?.querySelectorAll<HTMLElement>(FOCUSABLE) ?? []).filter(
        (el) => el === row || !rows.includes(el),
      );
      const at = stops.indexOf(active);
      if (at < 0) return undefined;
      return stops[back ? at - 1 : at + 1];
    }

    // The browser moves the focus after this listener. So when the close returns it to the opener,
    // Tab lands on the control after the opener.
    function leaveMenuOnTab(e: KeyboardEvent) {
      if (optsRef.current.enabled === false) return;
      const next = nextTabStop(e.shiftKey);
      if (next !== undefined) {
        e.preventDefault();
        next.focus();
        return;
      }
      optsRef.current.onClose();
    }

    function onKeyDown(e: KeyboardEvent) {
      if (e.key === "Escape") closeOnEscape(e);
      else if (nav === "menu" && e.key === "Tab") leaveMenuOnTab(e);
      else if (nav === "menu") moveMenuFocus(e);
      else if (e.key === "Tab") trapTab(e);
    }

    function onPointerDown(e: PointerEvent) {
      if (optsRef.current.enabled === false) return;
      const target = e.target as Node;
      if (ref.current?.contains(target)) return;
      for (const r of optsRef.current.excludeRefs ?? []) {
        if (r.current?.contains(target)) return;
      }
      optsRef.current.onClose();
    }

    document.addEventListener("keydown", onKeyDown, capture);
    if (closeOnOutsideClick) {
      document.addEventListener("pointerdown", onPointerDown, capture);
    }
    return () => {
      document.removeEventListener("keydown", onKeyDown, capture);
      document.removeEventListener("pointerdown", onPointerDown, capture);
    };
  }, [ref, nav, itemSelector, closeOnOutsideClick]);
}

// Cove disables the selection-bar button until its bulk-action handler settles, and a disabled
// button ignores `focus()`. Focus that the user has moved elsewhere stays there.
function returnFocusOnceEnabled(opener: Element | null): void {
  if (!(opener instanceof HTMLElement) || !opener.matches(":disabled")) return;
  const observer = new MutationObserver(() => {
    if (opener.matches(":disabled")) return;
    observer.disconnect();
    if (document.activeElement === null || document.activeElement === document.body) {
      opener.focus();
    }
  });
  observer.observe(opener, { attributes: true, attributeFilter: ["disabled"] });
}

/**
 * For a bulk-action handler, which has no React tree of its own. Resolves null on cancel, and when
 * the browser goes to another page.
 *
 * @param opener gets the focus back. A handler that awaits first has to read it before that, because
 * the disabled button loses the focus.
 *
 * @public
 */
export function presentOverlay<T>(
  render: (finish: (result: T | null) => void) => ReactElement,
  opener: Element | null = document.activeElement,
): Promise<T | null> {
  return new Promise<T | null>((resolve) => {
    const container = document.createElement("div");
    document.body.appendChild(container);
    const root = createRoot(container);

    let settled = false;
    function finish(result: T | null) {
      if (settled) return;
      settled = true;
      window.removeEventListener("popstate", cancel);
      root.unmount();
      container.remove();
      returnFocusOnceEnabled(opener);
      resolve(result);
    }

    function cancel() {
      finish(null);
    }
    window.addEventListener("popstate", cancel);

    root.render(render(finish));
  });
}
