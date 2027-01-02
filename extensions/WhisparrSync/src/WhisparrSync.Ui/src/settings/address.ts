import type { WhisparrSyncSettingsView } from "../wire";
import { BARE_HOST, fullAddressNeeded, CONNECT_WEB_ADDRESS } from "./settingsCopy";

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

/**
 * The same address on the host of the Cove page, or null where the browser can probably open it as
 * it is. A bare name, such as a container's, resolves only for the other containers on its network.
 *
 * @param pageHost the host this page is open at, which the browser does reach
 */
export function addressOnPageHost(address: string, pageHost: string): string | null {
  const [start = "", scheme = "", host = ""] =
    /^(https?:\/\/)([^/:?#]+)/i.exec(address.trim()) ?? [];
  const rest = address.trim().slice(start.length);
  const opens = [pageHost.toLowerCase(), "localhost"].includes(host.toLowerCase());
  return opens || !BARE_HOST.test(host) ? null : `${scheme}${pageHost}${rest}`;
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
