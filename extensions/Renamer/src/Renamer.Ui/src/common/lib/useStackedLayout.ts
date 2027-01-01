import { useSyncExternalStore } from "react";

// Below Cove's `sm` width, or too low for a list that scrolls inside the dialog, or a device with no
// hover. A cut name is read through its tooltip, which needs a pointer.
const STACKED = "(max-width: 639.98px), (max-height: 499.98px), (hover: none)";

function subscribe(onChange: () => void): () => void {
  const query = window.matchMedia(STACKED);
  query.addEventListener("change", onChange);
  return () => query.removeEventListener("change", onChange);
}

/** For a layout that classes cannot express. Use the `sm:` classes for everything else. */
export function useStackedLayout(): boolean {
  return useSyncExternalStore(subscribe, () => window.matchMedia(STACKED).matches);
}
