/**
 * Pure rules for the two addresses of Whisparr: the one Cove calls and the web address a browser
 * opens.
 *
 * Relative imports only, so this module runs with no environment.
 */
import type { WhisparrSyncSettingsView } from "../wire";
import { fullAddressNeeded } from "../common/ui/copy";
import { CONNECT_WEB_ADDRESS } from "./settingsCopy";

const hasHttpScheme = (address: string) => /^https?:\/\//i.test(address.trim());

/**
 * Trims space and trailing separators, and folds the case of the scheme and host. Nothing is added:
 * an address with no scheme is left without one, so it is refused and named rather than guessed at.
 */
function normaliseAddress(raw: string): string {
  const trimmed = raw.trim();
  let end = trimmed.length;
  while (trimmed.endsWith("/", end)) end -= 1;
  return trimmed.slice(0, end).replace(/^[^/]*\/\/[^/]*/, (origin) => origin.toLowerCase());
}

/**
 * Whether `next` points somewhere other than `previous`, and so whether a result taken against the
 * previous one still describes the field.
 *
 * Letter case counts in the path, because a reverse proxy can serve Whisparr under a path that is
 * case-sensitive.
 */
export function isAddressEdit(previous: string, next: string): boolean {
  return normaliseAddress(previous) !== normaliseAddress(next);
}

/**
 * Whether the Whisparr address is a bare name, such as a container's, which only the other
 * containers on its network resolve.
 */
export function isBareName(address: string): boolean {
  const host = /^https?:\/\/([^/:?#]+)/i.exec(address.trim())?.[1] ?? "";
  return /^[^.[]+$/.test(host) && host.toLowerCase() !== "localhost";
}

/**
 * What a typed web address needs before a browser can open it, or null where it is blank or has an
 * http scheme.
 */
export function webAddressRefusal(webAddress: string): string | null {
  return webAddress.trim() === "" || hasHttpScheme(webAddress)
    ? null
    : fullAddressNeeded(CONNECT_WEB_ADDRESS);
}

/**
 * Where a browser opens Whisparr: the web address, or the connection address while the web address
 * is blank. A web address with no http scheme counts as blank, as the server's own links read it.
 */
export function whisparrBase({ webAddress, connection }: WhisparrSyncSettingsView): string {
  return hasHttpScheme(webAddress) ? webAddress.trim() : connection.address;
}
