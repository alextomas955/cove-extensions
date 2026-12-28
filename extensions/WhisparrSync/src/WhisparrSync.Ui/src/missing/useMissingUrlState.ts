/**
 * Not Cove's own `useListUrlState`, which keeps the view under plain keys such as `q` and `page`.
 * Cove deletes those from the address on every change of tab.
 */
import { useCallback, useEffect, useState, useSyncExternalStore } from "react";

import { readMissingView, writeMissingView, type MissingView } from "./missingUrlLogic";

// Fired when Cove's own router changes the address.
const HOST_LOCATION_CHANGE = "cove-locationchange";

/** @returns the function that stops the calls */
function followAddress(listener: () => void): () => void {
  window.addEventListener("popstate", listener);
  window.addEventListener(HOST_LOCATION_CHANGE, listener);
  return () => {
    window.removeEventListener("popstate", listener);
    window.removeEventListener(HOST_LOCATION_CHANGE, listener);
  };
}

// Cove's "Include sub-studio content" control, as its studio page reads it from the address.
const includesSubStudios = () =>
  new URLSearchParams(window.location.search).get("includeSubStudios") === "true";

export function useIncludesSubStudios(): boolean {
  return useSyncExternalStore(followAddress, includesSubStudios);
}

/**
 * A change is laid over the view the address holds at that moment, because Cove's toolbar reports
 * one filter change as two calls.
 *
 * The address is replaced rather than pushed, so the back button leaves the tab. Cove's router
 * reads none of these keys, so no location event is sent.
 */
export function useMissingUrlState(): [MissingView, (change: Partial<MissingView>) => void] {
  const [view, setView] = useState<MissingView>(() => readMissingView(window.location.search));

  useEffect(() => followAddress(() => setView(readMissingView(window.location.search))), []);

  const write = useCallback((change: Partial<MissingView>) => {
    const search = writeMissingView(window.location.search, {
      ...readMissingView(window.location.search),
      ...change,
    });
    const query = search === "" ? "" : `?${search}`;
    const address = `${window.location.pathname}${query}${window.location.hash}`;
    window.history.replaceState(window.history.state, "", address);

    // Read back, so a navigation and a control's write take the same path.
    setView(readMissingView(window.location.search));
  }, []);

  return [view, write];
}
