import type { WhisparrSyncSettingsView } from "../wire";
import { fullAddressNeeded, CONNECT_WEB_ADDRESS } from "./settingsCopy";

const hasHttpScheme = (address: string) => /^https?:\/\//i.test(address.trim());

/** An address with no scheme is left without one, so it is refused rather than guessed at. */
function normaliseAddress(raw: string): string {
  const trimmed = raw.trim();
  let end = trimmed.length;
  while (trimmed.endsWith("/", end)) end -= 1;
  return trimmed.slice(0, end).replace(/^[^/]*\/\/[^/]*/, (origin) => origin.toLowerCase());
}

/**
 * Letter case counts in the path, because a reverse proxy can serve Whisparr under a path that is
 * case-sensitive.
 */
export function isAddressEdit(previous: string, next: string): boolean {
  return normaliseAddress(previous) !== normaliseAddress(next);
}

/** A bare name, such as a container's, resolves only for the other containers on its network. */
export function isBareName(address: string): boolean {
  const host = /^https?:\/\/([^/:?#]+)/i.exec(address.trim())?.[1] ?? "";
  return /^[^.[]+$/.test(host) && host.toLowerCase() !== "localhost";
}

export function webAddressRefusal(webAddress: string): string | null {
  return webAddress.trim() === "" || hasHttpScheme(webAddress)
    ? null
    : fullAddressNeeded(CONNECT_WEB_ADDRESS);
}

/** A web address with no http scheme counts as blank, as the server's own links read it. */
export function whisparrBase({ webAddress, connection }: WhisparrSyncSettingsView): string {
  return hasHttpScheme(webAddress) ? webAddress.trim() : connection.address;
}
