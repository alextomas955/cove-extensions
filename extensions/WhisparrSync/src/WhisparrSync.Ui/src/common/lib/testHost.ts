/**
 * A stand-in for the host's `extensionFetch`, for a test that drives the real generated client.
 *
 * A test mocks the host module with this one and scripts an answer per route it expects:
 *
 *   vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));
 *
 * A request nobody scripted is refused, so a test cannot pass on a call it did not mean to make.
 * Importing this module also registers the error interceptor, as the bundle entry does, so a
 * refusal reaches the code under test as the `ApiError` or `ProblemError` it meets in production.
 */
import "./wireErrors";

const PREFIX = "/api/extensions/com.alextomas955.whisparrsync/";

/** One request the code under test sent, with the route relative to this extension's prefix. */
export interface HostCall {
  readonly method: string;
  readonly route: string;
  readonly query: URLSearchParams;
  readonly body: unknown;
}

type Reply = (call: HostCall) => Promise<Response>;

const scripted = new Map<string, Reply>();

/** Every request sent since the last {@link resetHost}, in the order it was sent. */
export const hostCalls: HostCall[] = [];

/**
 * Answers every `method` request to `route` with `reply`.
 *
 * @param route the path after the extension's own prefix, with no query, such as `settings`
 * @param reply a function of the call, or a value answered as a JSON 200
 */
export function onRoute(method: string, route: string, reply: Reply | object): void {
  scripted.set(
    `${method} ${route}`,
    typeof reply === "function" ? (reply as Reply) : () => jsonResponse(reply),
  );
}

// The generated client reads a reply by its Content-Type, so a fake that answers with a bare
// Response and no header takes a different path through the client than the server does.

/** A reply the client can parse. `undefined` sends no body, which is what a 204 answers. */
export function jsonResponse(value: unknown, status = 200): Promise<Response> {
  return Promise.resolve(
    new Response(value === undefined ? null : JSON.stringify(value), {
      status,
      headers: { "Content-Type": "application/json" },
    }),
  );
}

/** The calls sent to one route, in order. */
export function callsTo(method: string, route: string): HostCall[] {
  return hostCalls.filter((call) => call.method === method && call.route === route);
}

export function resetHost(): void {
  scripted.clear();
  hostCalls.length = 0;
}

/** @public */
export function extensionFetch(path: string, init: RequestInit = {}): Promise<Response> {
  const url = new URL(path, "https://extension.invalid");
  const method = init.method ?? "GET";
  const route = url.pathname.startsWith(PREFIX) ? url.pathname.slice(PREFIX.length) : url.pathname;
  const body: unknown =
    typeof init.body === "string" && init.body !== "" ? JSON.parse(init.body) : undefined;
  const call: HostCall = { method, route, query: url.searchParams, body };
  hostCalls.push(call);

  const reply = scripted.get(`${method} ${route}`);
  return reply === undefined
    ? Promise.reject(new Error(`unscripted request: ${method} ${route}`))
    : reply(call);
}
