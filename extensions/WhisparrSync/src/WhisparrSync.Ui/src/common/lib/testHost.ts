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
import type { CoveAuthorizationDenial, ExtensionProblemDetails } from "../../wire";
import type { Answer, AnswerOf, Method } from "./testRoutes";
import "./wireErrors";

const PREFIX = "/api/extensions/com.alextomas955.whisparrsync/";

/** One request the code under test sent, with the route relative to this extension's prefix. */
export interface HostCall {
  readonly method: string;
  readonly route: string;
  readonly query: URLSearchParams;
  readonly body: unknown;
}

/** An answer that is not the route's own success body. Built by {@link errorAnswer}. */
class ErrorAnswer {
  readonly #status: number;
  readonly #body: string | null;
  readonly #type: string;

  constructor(status: number, body: string | null, type: string) {
    this.#status = status;
    this.#body = body;
    this.#type = type;
  }

  respond(): Response {
    return new Response(this.#body, {
      status: this.#status,
      headers: { "Content-Type": this.#type },
    });
  }
}

/** What one route can answer: its own success body, or a failure. */
export type RouteAnswer<M extends Method, Route extends string> = AnswerOf<M, Route> | ErrorAnswer;

type Reply<Given> = Given | ((call: HostCall) => Given | Promise<Given>);

// `never` for a route the server does not have. A function that never answers gives no value to
// check, so the route itself has to refuse it.
type RouteReply<M extends Method, Route extends string> = [AnswerOf<M, Route>] extends [never]
  ? never
  : Reply<RouteAnswer<M, Route>>;

type AnyAnswer = Answer | ErrorAnswer;

const scripted = new Map<string, (call: HostCall) => AnyAnswer | Promise<AnyAnswer>>();

/** Every request sent since the last {@link resetHost}, in the order it was sent. */
export const hostCalls: HostCall[] = [];

/**
 * Answers every `method` request to `route` with `reply`.
 *
 * @param route the path after the extension's own prefix, with no query, such as `settings`
 * @param reply the route's answer, or a function of the call that gives one
 */
export function onRoute<M extends Method, Route extends string>(
  method: M,
  route: Route,
  reply: RouteReply<M, Route>,
): void;
export function onRoute(method: string, route: string, reply: Reply<AnyAnswer>): void {
  scripted.set(`${method} ${route}`, typeof reply === "function" ? reply : () => reply);
}

/**
 * A failed request's answer.
 *
 * @param body a problem or a denial, or the page a proxy answers with. A failure Cove itself does
 *   not describe carries none.
 */
export function errorAnswer(
  status: 400 | 401 | 403 | 404 | 409 | 500 | 502 | 503,
  body?: ExtensionProblemDetails | CoveAuthorizationDenial | string,
): ErrorAnswer {
  if (typeof body !== "object") return new ErrorAnswer(status, body ?? null, "text/html");
  // Cove writes its own denial as plain JSON, and a denial has no `type`.
  const mediaType = "type" in body ? "application/problem+json" : "application/json";
  return new ErrorAnswer(status, JSON.stringify(body), mediaType);
}

/** A success whose body the connection cut short. */
export const TRUNCATED_ANSWER = new ErrorAnswer(200, "{", "application/json");

/** A request the server never answers. */
export const neverAnswers = (): Promise<never> => new Promise(() => undefined);

/** The calls sent to one route, in order. */
export function callsTo(method: string, route: string): HostCall[] {
  return hostCalls.filter((call) => call.method === method && call.route === route);
}

export function resetHost(): void {
  scripted.clear();
  hostCalls.length = 0;
}

/** @public */
export async function extensionFetch(path: string, init: RequestInit = {}): Promise<Response> {
  const url = new URL(path, "https://extension.invalid");
  const method = init.method ?? "GET";
  const route = url.pathname.startsWith(PREFIX) ? url.pathname.slice(PREFIX.length) : url.pathname;
  const body: unknown =
    typeof init.body === "string" && init.body !== "" ? JSON.parse(init.body) : undefined;
  const call: HostCall = { method, route, query: url.searchParams, body };
  hostCalls.push(call);

  const reply = scripted.get(`${method} ${route}`);
  if (reply === undefined) {
    throw new Error(`unscripted request: ${method} ${route}`);
  }
  const answer = await reply(call);
  // The generated client reads a reply by its Content-Type.
  return answer instanceof ErrorAnswer
    ? answer.respond()
    : new Response(JSON.stringify(answer), { headers: { "Content-Type": "application/json" } });
}
