import { useEffect, useRef, type RefObject } from "react";

/**
 * The browser drops focus to the top of the page when a focused button goes away.
 *
 * @param said whether what came of the press is on screen, which can be later than `gone`
 * @param preventScroll for a place that the user can have scrolled away from
 * @returns the element to focus in the button's place, which needs `tabIndex={-1}`
 */
export function useKeptFocus<Place extends HTMLElement = HTMLDivElement>(
  gone: boolean,
  said: boolean,
  preventScroll = false,
): RefObject<Place | null> {
  const place = useRef<Place>(null);
  useEffect(() => {
    if (gone && document.activeElement === document.body) place.current?.focus({ preventScroll });
  }, [gone, said, preventScroll]);
  return place;
}
