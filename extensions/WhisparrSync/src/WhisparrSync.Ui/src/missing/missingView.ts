// Prefixed, because Cove's tab switch deletes its own list keys from the address, also on the
// change into this tab.
const MISSING_URL_KEYS = {
  q: "wsmQ",
  page: "wsmPage",
  perPage: "wsmPerPage",
  sort: "wsmSort",
  filters: "wsmFilters",
} as const;

const DEFAULT_PER_PAGE = 40;

/** The server refuses a larger page. */
export const MAX_PER_PAGE = 100;

export interface MissingView {
  readonly q: string;
  /** Counted from one. */
  readonly page: number;
  readonly perPage: number;
  /** The server's own name for one ordering, direction included, or null for its default. */
  readonly sort: string | null;
  /** Keyed by the facet keys the server issued. */
  readonly filters: Readonly<Record<string, string>>;
}

const DEFAULT_MISSING_VIEW: MissingView = {
  q: "",
  page: 1,
  perPage: DEFAULT_PER_PAGE,
  sort: null,
  filters: {},
};

export function readMissingView(search: string): MissingView {
  const params = new URLSearchParams(search);
  return {
    q: params.get(MISSING_URL_KEYS.q) ?? DEFAULT_MISSING_VIEW.q,
    page: readWhole(params.get(MISSING_URL_KEYS.page), DEFAULT_MISSING_VIEW.page),
    perPage: Math.min(
      readWhole(params.get(MISSING_URL_KEYS.perPage), DEFAULT_MISSING_VIEW.perPage),
      MAX_PER_PAGE,
    ),
    sort: emptyToNull(params.get(MISSING_URL_KEYS.sort)),
    filters: readFilters(params.get(MISSING_URL_KEYS.filters)),
  };
}

/** A key at its default is absent, and a key this tab does not own is kept. */
export function writeMissingView(search: string, view: MissingView): string {
  const params = new URLSearchParams(search);
  set(params, MISSING_URL_KEYS.q, view.q === "" ? null : view.q);
  set(params, MISSING_URL_KEYS.page, view.page <= 1 ? null : String(view.page));
  set(
    params,
    MISSING_URL_KEYS.perPage,
    view.perPage === DEFAULT_PER_PAGE ? null : String(view.perPage),
  );
  set(params, MISSING_URL_KEYS.sort, view.sort);
  set(params, MISSING_URL_KEYS.filters, encodeFilters(view.filters));
  return params.toString();
}

function set(params: URLSearchParams, key: string, value: string | null): void {
  if (value === null || value === "") {
    params.delete(key);
    return;
  }
  params.set(key, value);
}

// A shared link is edited by hand, and a broken one should still show the catalogue.
function readWhole(raw: string | null, fallback: number): number {
  const parsed = Number(raw);
  return Number.isInteger(parsed) && parsed > 0 ? parsed : fallback;
}

function emptyToNull(raw: string | null): string | null {
  return raw === null || raw === "" ? null : raw;
}

// Each pair is its own encoded segment, so a value that holds a separator survives.
function readFilters(raw: string | null): Readonly<Record<string, string>> {
  if (raw === null || raw === "") {
    return {};
  }

  const filters: Record<string, string> = {};
  for (const pair of raw.split(",")) {
    const at = pair.indexOf(":");
    if (at <= 0) {
      continue;
    }
    const key = decoded(pair.slice(0, at));
    const value = decoded(pair.slice(at + 1));
    if (key !== null && key !== "" && value !== null && value !== "") {
      filters[key] = value;
    }
  }
  return filters;
}

function decoded(raw: string): string | null {
  try {
    return decodeURIComponent(raw);
  } catch {
    return null;
  }
}

/** The page read and a run over the whole list send the same ones, so both cover the same list. */
export function narrowingQuery({ q, filters }: Pick<MissingView, "q" | "filters">): {
  readonly q?: string;
  readonly filters?: string;
} {
  const encoded = encodeFilters(filters);
  return { ...(q === "" ? {} : { q }), ...(encoded === "" ? {} : { filters: encoded }) };
}

/** Sorted, so one selection encodes the same however the object was built. */
function encodeFilters(filters: Readonly<Record<string, string>>): string {
  return Object.entries(filters)
    .filter(([key, value]) => key !== "" && value !== "")
    .sort(([left], [right]) => (left < right ? -1 : 1))
    .map(([key, value]) => `${encodeURIComponent(key)}:${encodeURIComponent(value)}`)
    .join(",");
}
