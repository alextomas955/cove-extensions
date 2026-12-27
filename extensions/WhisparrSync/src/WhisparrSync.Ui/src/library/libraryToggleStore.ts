/**
 * Module scope, because the toolbar control and the card badges are separate slot instances that
 * share one boolean. Local storage keeps it across a reload.
 */
import { useSyncExternalStore } from "react";

const STORED_KEY = "whisparrSync.libraryStatusOn";

// Storage the browser refuses to the page throws on access, and then the badges start off.
function readStored(): boolean {
  try {
    return localStorage.getItem(STORED_KEY) === "true";
  } catch {
    return false;
  }
}

let statusOn = readStored();
const listeners = new Set<() => void>();

export function toggleLibraryStatus(): void {
  statusOn = !statusOn;
  try {
    localStorage.setItem(STORED_KEY, String(statusOn));
  } catch {
    // The flip still holds for this page; only the next load forgets it.
  }
  for (const listener of listeners) listener();
}

export function libraryStatusOn(): boolean {
  return statusOn;
}

export function subscribeLibraryStatus(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function useLibraryStatusOn(): boolean {
  return useSyncExternalStore(subscribeLibraryStatus, libraryStatusOn);
}
