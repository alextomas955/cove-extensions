/**
 * The hand-rolled overlay foundation shared by the extensions' popovers and dialogs: a focus +
 * keyboard + outside-click hook, and an imperative mounter for overlays opened from a bulk-action
 * handler that owns no React tree.
 *
 * Not a native `<dialog>`. `showModal()` makes the rest of the host page inert and draws the dialog
 * above the host's own portalled overlays, such as its toasts. It also turns Escape into a browser
 * close request, which a page cannot always block, so `enabled: false` would not reliably hold a
 * dialog open.
 */
import { useEffect, useLayoutEffect, useRef } from "react";
import type { ReactElement, RefObject } from "react";
import { createRoot } from "react-dom/client";

// The tab-order set for the dialog focus trap.
const FOCUSABLE =
  'a[href], button:not([disabled]), textarea:not([disabled]), input:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])';

const DEFAULT_MENU_ITEM_SELECTOR = '[role^="menuitem"]';

/**
 * The rows under `root` matching `selector` that can take focus.
 *
 * The exclusion belongs to the focus logic rather than to the selector, so a caller supplying its
 * own `itemSelector` gets it too. A disabled button matches a role selector and ignores `focus()`,
 * so `document.activeElement` never changes, `indexOf` reads the same index back on the next press,
 * and the roving focus is pinned on that row with no error. An `aria-disabled` row stays in, as the
 * WAI-ARIA menu pattern asks, so a reader reaches it and hears why it is unavailable.
 */
function focusableMenuItems(root: HTMLElement | null, selector: string): HTMLElement[] {
  return Array.from(root?.querySelectorAll<HTMLElement>(selector) ?? []).filter(
    (item) => !item.hasAttribute("disabled"),
  );
}

export interface OverlayKeysOptions {
  onClose: () => void;
  /**
   * "menu": ArrowUp/Down roving focus over `itemSelector`, capture-phase Escape that stops
   * propagation, so no other handler on the page sees the key, and Tab closes the menu. The rows are
   * one Tab stop, and a control in the ref that is not a row, such as a link in a notice, is
   * another. Tab moves between them first.
   * "dialog": Tab focus-trap over the focusable set, bubble-phase Escape marked with
   * `preventDefault`. The mark does not contain the key: it still reaches every other document and
   * window handler, and only one that reads `defaultPrevented` leaves it alone. Cove's bulk-edit
   * dialog reads it; its entity edit modal and its video queue do not, so a dialog opened over
   * either of those closes both on one Escape.
   */
  nav: "menu" | "dialog";
  /**
   * menu mode; default `[role^="menuitem"]` - the prefix form also catches menuitemcheckbox/radio.
   * A matching row that is disabled is skipped by the roving focus.
   */
  itemSelector?: string;
  /** default true → a capture-phase document pointerdown outside the ref closes the overlay. */
  closeOnOutsideClick?: boolean;
  /** Containers that do NOT count as "outside" (e.g. a menu's own trigger button). */
  excludeRefs?: readonly RefObject<HTMLElement | null>[];
  /** false suspends Escape/outside-click without unwiring the trap (the dialog's `pending`). default true. */
  enabled?: boolean;
  /** dialog mode: restore focus to the opener on unmount. default `nav === "dialog"`. */
  restoreFocus?: boolean;
}

/**
 * Focus-first-on-open + Escape + (arrow roving | Tab trap) + outside-click for a mounted overlay.
 *
 * @remarks
 * `enabled` gates only the cancels, Escape and outside-click. The Tab trap keeps running while
 * suspended, and toggling it re-runs neither focus-first nor the opener captured for restore.
 */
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

  // Every per-render option is read through this ref, so the listener effect never re-attaches on
  // their identity and focus-first stays a mount-once run.
  //
  // The write must be a layout effect. A passive effect runs after the browser may already have
  // painted and delivered input, so a key event arriving in that gap would read the previous
  // render's values - for `enabled`, a cancel suppressed by an operation that has already finished.
  // `enabled` is read from the ref and kept out of the deps below for the same reason:
  // re-subscribing the listener to pick up a new value reintroduces the gap.
  const optsRef = useRef(options);
  useLayoutEffect(() => {
    optsRef.current = options;
  });

  // Runs once per open: re-running on an option change would steal focus back mid-interaction.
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
        // A control inside the dialog may have taken this Escape already, as a combobox does to put
        // its suggestion list away. The same mark this sets for the host page is read from below,
        // so one Escape is one action. Menu mode listens in the capture phase, where nothing inside
        // has run yet and the mark is always clear.
        if (e.defaultPrevented) return;
        e.preventDefault();
      }
      optsRef.current.onClose();
    }

    function moveMenuFocus(e: KeyboardEvent) {
      if (e.key !== "ArrowDown" && e.key !== "ArrowUp") return;
      e.preventDefault();
      const list = menuItems();
      // Empty is every row disabled, which is what an action in flight leaves. Returning leaves
      // the focus where it is, because there is nothing to move it to.
      if (list.length === 0) return;
      const down = e.key === "ArrowDown";
      const current = list.indexOf(document.activeElement as HTMLElement);
      // -1 is focus on nothing in the list, which is the state a settled press leaves: the
      // pressed row is disabled while its action runs, the browser moves focus off it, and the
      // rows re-enable. An arrow press from there enters the list at the end it points at, in
      // both directions; a wrap from inside the list is the modulus.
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
      // A control disabled while it holds focus loses it to the page body, and the browser's own Tab
      // from there can leave the dialog.
      const outside = !panel.contains(active);
      if (e.shiftKey && (outside || active === firstEl)) {
        e.preventDefault();
        lastEl.focus();
      } else if (!e.shiftKey && (outside || active === lastEl)) {
        e.preventDefault();
        firstEl.focus();
      }
    }

    // Where Tab goes from the focused control while the overlay still has a stop on that side: a
    // control outside the rows, or the rows, entered at the first one.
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

    // Tab leaves a menu, as in the WAI-ARIA menu button pattern. The browser moves the focus after
    // this listener's microtasks have run, so where the close hands focus back to the opener the
    // Tab lands on the control after the opener rather than past the end of the page.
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

// Cove disables the selection-bar control that ran a bulk-action handler until the handler
// settles, and a disabled control ignores focus(), so the hand-back to it waits until the host
// enables it again. Focus the reader has moved elsewhere in the meantime stays where it is.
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
 * Imperatively mount an overlay outside any React tree, for a bulk-action handler that owns no tree
 * of its own. `finish` is single-shot: it unmounts the root, removes the container and resolves the
 * promise. `null` is the cancel value. Where the control that held focus when the overlay opened is
 * disabled at the close, focus goes back to it once it is enabled again.
 *
 * @public
 */
export function presentOverlay<T>(
  render: (finish: (result: T | null) => void) => ReactElement,
): Promise<T | null> {
  const opener = document.activeElement;
  return new Promise<T | null>((resolve) => {
    const container = document.createElement("div");
    document.body.appendChild(container);
    const root = createRoot(container);

    let settled = false;
    function finish(result: T | null) {
      if (settled) return;
      settled = true;
      root.unmount();
      container.remove();
      returnFocusOnceEnabled(opener);
      resolve(result);
    }

    root.render(render(finish));
  });
}
