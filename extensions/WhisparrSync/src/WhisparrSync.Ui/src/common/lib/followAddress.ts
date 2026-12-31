// Fired when Cove's own router changes the address.
const HOST_LOCATION_CHANGE = "cove-locationchange";

/** @returns the function that stops the calls */
export function followAddress(listener: () => void): () => void {
  window.addEventListener("popstate", listener);
  window.addEventListener(HOST_LOCATION_CHANGE, listener);
  return () => {
    window.removeEventListener("popstate", listener);
    window.removeEventListener(HOST_LOCATION_CHANGE, listener);
  };
}
