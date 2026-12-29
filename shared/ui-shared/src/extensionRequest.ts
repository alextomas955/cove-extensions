// Not in the barrel, so that importing the barrel does not load Cove's fetch.
import { extensionFetch } from "@cove/runtime/api";

/**
 * A request the server answered with a status outside 2xx.
 *
 * A dropped connection, an abort and a 2xx reply that could not be read are not one of these: in
 * none of them did the server refuse anything.
 */
export class ApiError extends Error {
  readonly status: number;

  /** A problem body's `detail`, else whatever the route sent. */
  readonly body: string;

  readonly path: string;

  constructor(status: number, body: string, path: string) {
    super(`API ${String(status)} ${path}: ${body}`);
    this.status = status;
    this.body = body;
    this.path = path;
    this.name = "ApiError";
  }
}

/**
 * Whether the server refused the request before it did any of the work. A route authorizes and
 * validates before it changes anything, so after a 4xx nothing has changed.
 *
 * Any other failure leaves the outcome unknown, and what the user is told must say so.
 */
export function isRefusal(err: unknown): boolean {
  return err instanceof ApiError && err.status < 500;
}

export function errorText(err: unknown): string {
  if (err instanceof ApiError) return `${String(err.status)} ${err.body}`;
  return err instanceof Error ? err.message : String(err);
}

/**
 * `extensionFetch` takes a URL and an init, and refuses anything outside Cove's `/api/`. The
 * generated client calls its fetch with one built `Request`.
 */
const fetchThroughHost: typeof fetch = async (input, init) => {
  const request = input instanceof Request ? input : new Request(input, init);
  const { pathname, search } = new URL(request.url);

  // fetch refuses a GET or HEAD that has a body, even an empty one.
  const body =
    request.method === "GET" || request.method === "HEAD" ? undefined : await request.text();

  return extensionFetch(pathname + search, {
    method: request.method,
    headers: request.headers,
    body,
    signal: request.signal,
  });
};

// A test in the node environment has no `location`, although the type says it always exists.
const ORIGIN = typeof location === "undefined" ? "https://extension.invalid" : location.origin;

/** A plain `fetch` sends no credential, so Cove would answer 401. */
const HOST_CLIENT_CONFIG = {
  // The client builds a `Request`, which refuses a relative URL outside a browser. The adapter
  // above drops the origin again.
  baseUrl: ORIGIN,
  fetch: fetchThroughHost,
  // `useQuery` marks a query failed only when its function throws.
  throwOnError: true,
  // Every route answers JSON. A Cove that is starting has no extension routes yet and answers with its
  // own web page, which the client would otherwise hand over as the data.
  parseAs: "json",
} as const;

/**
 * Only generated code calls this: `scripts/generate-wire-types.mjs` names it.
 *
 * @public
 */
export function createClientConfig<T extends object>(config: T): T & typeof HOST_CLIENT_CONFIG {
  return { ...config, ...HOST_CLIENT_CONFIG };
}

/**
 * `detail` and `title` are RFC 9457, and neither is mandatory. `message` is what Cove's own
 * authorization writes when it refuses a request before the extension is reached.
 */
interface ProblemText {
  detail?: unknown;
  title?: unknown;
  message?: unknown;
}

function readable(error: unknown): string {
  if (typeof error === "string") return error;
  if (error instanceof Error) return error.message;
  if (typeof error === "object") {
    const { detail, title, message } = error as ProblemText;
    if (typeof detail === "string" && detail) return detail;
    if (typeof title === "string" && title) return title;
    if (typeof message === "string" && message) return message;
  }
  try {
    return JSON.stringify(error) || "";
  } catch {
    return String(error);
  }
}

/** A Response that was constructed rather than fetched has an empty URL, which does not parse. */
function pathOf(response: Response): string {
  try {
    return new URL(response.url).pathname;
  } catch {
    return response.url;
  }
}

/**
 * Turns a refused request into an {@link ApiError}. The client throws only the parsed body, so the
 * status has to be read from the Response here.
 *
 * @param refusalFor builds a more specific error from the thrown body, or answers null to take the
 *   plain {@link ApiError}
 */
export function hostErrorInterceptor(
  refusalFor: (
    thrown: unknown,
    status: number,
    text: string,
    path: string,
  ) => ApiError | null = () => null,
): (error: unknown, response: Response | undefined) => unknown {
  return (error, response) => {
    // The request never completed, so there is no status to report.
    if (!response) return error;

    // The route ran, and only its reply was lost. An ApiError here would read as work the server
    // refused.
    if (response.ok) {
      return new Error(`the server's reply could not be read: ${readable(error)}`);
    }

    const text = readable(error) || response.statusText;
    const path = pathOf(response);
    return (
      refusalFor(error, response.status, text, path) ?? new ApiError(response.status, text, path)
    );
  };
}
