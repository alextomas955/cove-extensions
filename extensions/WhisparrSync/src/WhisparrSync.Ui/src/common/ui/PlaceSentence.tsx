/**
 * A sentence with each place it names drawn as a link to that place. The sentence stays one string,
 * because the same string is also a control's title and accessible name, where a link cannot go.
 *
 * A Cove place opens through Cove's navigation, so a page with unsaved changes can keep the user.
 */
import { createContext, use, type CSSProperties, type MouseEvent, type ReactNode } from "react";
import { ExternalLink } from "lucide-react";
import { navigateToUrl } from "@cove/runtime/components";

import { OPENS_IN_A_NEW_TAB, SETTINGS_HREF, SETTINGS_PATH } from "./copy";

const COVE_PLACES: readonly (readonly [string, string])[] = [
  [SETTINGS_PATH, SETTINGS_HREF],
  ["Settings → Operations → Jobs", "/settings/operations/jobs"],
  ["Settings → Operations → Scan & Generate", "/settings/operations/scan-generate"],
  ["Settings → Operations → Maintenance", "/settings/operations/maintenance"],
  ["Settings → Data Sources & Data → Metadata Servers", "/settings/data-sources/metadata-servers"],
  ["Settings → Library → Paths & Storage", "/settings/library/paths-storage"],
  ["Settings → System Info → Logs", "/settings/system-info/logs"],
];

// Each page sits under Whisparr's web address. The exclusions are a section of the Import Lists
// page, which has no route of its own.
const WHISPARR_PLACES: readonly (readonly [string, string])[] = [
  ["Whisparr's Settings → General", "/settings/general"],
  ["Whisparr's Settings → Media Management", "/settings/mediamanagement"],
  ["Whisparr's Settings → Profiles", "/settings/profiles"],
  ["Whisparr's Settings → Indexers", "/settings/indexers"],
  ["Whisparr's Settings → Connect", "/settings/connect"],
  ["Whisparr's Settings → Import Lists → Import List Exclusions", "/settings/importlists"],
  ["Whisparr's Activity → Queue", "/activity/queue"],
  ["Whisparr's System → Log Files", "/system/logs/files"],
  ["Whisparr's System → Status", "/system/status"],
];

/**
 * Underlined at rest, as Cove's own links inside text are: the accent alone is too close to the
 * text colour to mark a link.
 */
export const IN_TEXT_LINK_CLASS =
  "text-accent underline decoration-accent/40 underline-offset-4 hover:text-accent/80";

export const FOCUS_RING = "focus:outline-none focus:ring-2 focus:ring-accent";

/**
 * Whether a Cove place is drawn as a link. False for an account without Cove's settings pages,
 * which Cove would send to its own page. Each root Cove or an overlay mounts provides it.
 */
export const CoveLinksContext = createContext(false);

interface Place {
  at: number;
  text: string;
  href: string;
  external: boolean;
}

export function InAppLink({
  href,
  onFollow,
  className = IN_TEXT_LINK_CLASS,
  style,
  children,
}: Readonly<{
  href: string;
  /** For an overlay Cove does not unmount with the page. */
  onFollow?: () => void;
  /** Replaces the look of a link inside text. */
  className?: string;
  style?: CSSProperties;
  children: ReactNode;
}>) {
  return (
    <a
      href={href}
      className={className}
      style={style}
      onClick={(event: MouseEvent<HTMLAnchorElement>) => {
        // A modified press keeps the browser's own handling, such as opening a new tab.
        if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
          return;
        }
        event.preventDefault();
        // False means a page with unsaved changes kept the user where they are.
        if (navigateToUrl(href)) {
          onFollow?.();
        }
      }}
    >
      {children}
    </a>
  );
}

function WhisparrLink({ href, children }: Readonly<{ href: string; children: ReactNode }>) {
  return (
    <a href={href} target="_blank" rel="noreferrer" className={IN_TEXT_LINK_CLASS}>
      {children}
      <ExternalLink className="ml-0.5 inline h-3 w-3" aria-hidden="true" />
      <span className="sr-only"> {OPENS_IN_A_NEW_TAB}</span>
    </a>
  );
}

// The place that starts earliest in `rest`. A Whisparr place starts before the Cove-looking
// `Settings → …` tail inside it, so the earliest start is the whole place.
function firstPlace(
  rest: string,
  whisparrBase: string | undefined,
  coveLinks: boolean,
): Place | null {
  const candidates: Place[] = coveLinks
    ? COVE_PLACES.map(([text, href]) => ({
        at: rest.indexOf(text),
        text,
        href,
        external: false,
      }))
    : [];
  if (whisparrBase !== undefined) {
    const base = whisparrBase.endsWith("/") ? whisparrBase.slice(0, -1) : whisparrBase;
    for (const [text, route] of WHISPARR_PLACES) {
      candidates.push({ at: rest.indexOf(text), text, href: `${base}${route}`, external: true });
    }
  }
  let first: Place | null = null;
  for (const candidate of candidates) {
    if (candidate.at !== -1 && (first === null || candidate.at < first.at)) first = candidate;
  }
  return first;
}

export function PlaceSentence({
  sentence,
  whisparrBase,
  onFollow,
}: Readonly<{
  sentence: string;
  /** Known on the settings page only. */
  whisparrBase?: string;
  /** For an overlay Cove does not unmount with the page. */
  onFollow?: () => void;
}>) {
  const coveLinks = use(CoveLinksContext);
  const parts: ReactNode[] = [];
  let rest = sentence;
  let key = 0;
  for (let place = firstPlace(rest, whisparrBase, coveLinks); place !== null;) {
    key += 1;
    parts.push(
      rest.slice(0, place.at),
      place.external ? (
        <WhisparrLink key={key} href={place.href}>
          {place.text}
        </WhisparrLink>
      ) : (
        <InAppLink key={key} href={place.href} onFollow={onFollow}>
          {place.text}
        </InAppLink>
      ),
    );
    rest = rest.slice(place.at + place.text.length);
    place = firstPlace(rest, whisparrBase, coveLinks);
  }
  parts.push(rest);

  return <>{parts}</>;
}
