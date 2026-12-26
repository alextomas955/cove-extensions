import { useEffect, useRef, type RefObject } from "react";

/**
 * Keeps keyboard focus near a pressed button that goes away once its press is answered. The browser
 * then drops focus to the top of the page.
 *
 * @param gone whether the button went away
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
