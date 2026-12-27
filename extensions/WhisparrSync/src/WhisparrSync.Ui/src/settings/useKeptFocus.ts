import { useEffect, useRef, type RefObject } from "react";

/**
 * The browser drops focus to the top of the page when a focused button goes away.
 *
 * @param said whether what came of the press is on screen, which can be later than `gone`
 * @returns the element to focus in the button's place, which needs `tabIndex={-1}`
 */
export function useKeptFocus(gone: boolean, said: boolean): RefObject<HTMLDivElement | null> {
  const place = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (gone && document.activeElement === document.body) place.current?.focus();
  }, [gone, said]);
  return place;
}
