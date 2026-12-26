/**
 * The catalogue tab's view, kept in the page URL. The tab shell mounts this hook once and hands
 * the view to the controls under it.
 *
 * Cove's own `useListUrlState` does not fit. Cove does not export it to extensions, and it writes
 * plain keys such as `q` and `page`, which Cove deletes from the address on every change of tab.
 */
import { useCallback, useEffect, useState } from "react";

import { readMissingView, writeMissingView, type MissingView } from "./missingUrlLogic";

// The host event fired when its own router changes the address.
const HOST_LOCATION_CHANGE = "cove-locationchange";

/**
 * Calls `listener` whenever the browser's history or the host's router moves the address.
 *
 * @returns the function that stops the calls
 */
function followAddress(listener: () => void): () => void {
  window.addEventListener("popstate", listener);
  window.addEventListener(HOST_LOCATION_CHANGE, listener);
  return () => {
    window.removeEventListener("popstate", listener);
    window.removeEventListener(HOST_LOCATION_CHANGE, listener);
  };
}

/**
 * The view the address describes, and a way to change parts of it.
 *
 * A change is laid over the view the address holds at that moment. Cove's toolbar reports one filter
 * change as two calls, and the second one must not put back what the first one changed.
 *
 * The address is rewritten by replacement rather than pushed, so the back button leaves the tab
 * rather than stepping through half-typed searches. The host router reads none of these keys, so
 * no location event is dispatched: re-parsing the route would remount the tab for nothing.
 *
 * @returns the current view and a writer that rewrites the address and the view together
 */
export function useMissingUrlState(): [MissingView, (change: Partial<MissingView>) => void] {
  const [view, setView] = useState<MissingView>(() => readMissingView(window.location.search));

  useEffect(
    () =>
      followAddress(() => {
        setView(readMissingView(window.location.search));
      }),
    [],
  );

  const write = useCallback((change: Partial<MissingView>) => {
    const search = writeMissingView(window.location.search, {
      ...readMissingView(window.location.search),
      ...change,
    });
    const query = search === "" ? "" : `?${search}`;
    const address = `${window.location.pathname}${query}${window.location.hash}`;
    window.history.replaceState(window.history.state, "", address);

    // Read back rather than answered with what was asked for, so a navigation and a control's
    // write deliver the same shape through the same path.
    setView(readMissingView(window.location.search));
  }, []);

  return [view, write];
}
