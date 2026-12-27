/**
 * A stand-in for the host's `extensionFetch`, for a test that drives the real generated client.
 *
 * Each UI makes one in `src/common/lib/testHost.ts`, and its tests resolve `@cove/runtime/api` to
 * that module. A test scripts an answer per route it expects. A request nobody scripted is refused,
 * so a test cannot pass on a call it did not mean to make.
 */

/** One route of an extension, as the wire generator writes it to `routes.gen.ts`. */
interface AnyRoute {
  readonly method: string;
  readonly path: string;
  readonly answer: unknown;
}

type Segment<PathSegment extends string> = PathSegment extends `{${string}}` ? string : PathSegment;

// Compared one segment at a time, because `${string}` in a template also takes a "/".
type Fits<Given extends string, Path extends string> = Given extends `${infer Head}/${infer Tail}`
  ? Path extends `${infer PathHead}/${infer PathTail}`
    ? Head extends Segment<PathHead>
      ? Fits<Tail, PathTail>
      : false
    : false
  : Path extends `${string}/${string}`
    ? false
    : Given extends Segment<Path>
      ? true
      : false;

type AnswerOn<One, M, Given extends string> = One extends {
  method: M;
  path: infer Path extends string;
  answer: infer Answer;
}
  ? Fits<Given, Path> extends true
    ? Answer
    : never
  : never;

/**
 * What the server answers a `M` request to the path `Given` with. `never` where it has no such route.
 *
 * For a union of paths, the answer every one of them can give. A conditional type infers that
 * intersection from a parameter position.
 */
export type AnswerOf<Route extends AnyRoute, M extends Route["method"], Given extends string> = (
  Given extends unknown ? (answer: AnswerOn<Route, M, Given>) => void : never
) extends (answer: infer Every) => void
  ? Every
  : never;

/** One request the code under test sent, with the route relative to the extension's prefix. */
export interface HostCall {
  readonly method: string;
  readonly route: string;
  readonly query: URLSearchParams;
  readonly body: unknown;
  /** Aborted once the code under test gave up on the request. */
  readonly signal: AbortSignal | null | undefined;
}

/** An answer that is not the route's own success body. */
class RawAnswer {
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
export type RouteAnswer<Route extends AnyRoute, M extends Route["method"], Given extends string> =
  AnswerOf<Route, M, Given> | RawAnswer;

type Reply<Answer> = Answer | ((call: HostCall) => Answer | Promise<Answer>);

// `never` for a route the server does not have. A function that never answers gives no value to
// check, so the route itself has to refuse it.
type RouteReply<Route extends AnyRoute, M extends Route["method"], Given extends string> = [
  AnswerOf<Route, M, Given>,
] extends [never]
  ? never
  : Reply<RouteAnswer<Route, M, Given>>;

/** A success whose body the connection cut short. */
export function truncatedAnswer(status: 200 | 202 = 200): RawAnswer {
  return new RawAnswer(status, "{", "application/json");
}

/** A request the server never answers. */
export const neverAnswers = (): Promise<never> => new Promise(() => undefined);

/**
 * Makes the stand-in for one extension.
 *
 * @typeParam Wire every route of the extension, generated as `WireRoute`, and the bodies that a
 *   refusal of its server carries
 */
export function createTestHost<Wire extends { route: AnyRoute; refusal: object }>(
  extensionId: string,
) {
  type Route = Wire["route"];
  type AnyAnswer = Route["answer"] | RawAnswer;

  const prefix = `/api/extensions/${extensionId}/`;
  const scripted = new Map<string, (call: HostCall) => AnyAnswer | Promise<AnyAnswer>>();

  /** Every request sent since the last `resetHost`, in the order it was sent. */
  const hostCalls: HostCall[] = [];

  /**
   * Answers every `method` request to `route` with `reply`.
   *
   * @param route the path after the extension's own prefix, with no query, such as `settings`
   * @param reply the route's answer, or a function of the call that gives one
   */
  function onRoute<M extends Route["method"], Given extends string>(
    method: M,
    route: Given,
    reply: RouteReply<Route, M, Given>,
  ): void;
  function onRoute(method: string, route: string, reply: Reply<AnyAnswer>): void {
    scripted.set(
      `${method} ${route}`,
      typeof reply === "function"
        ? (reply as (call: HostCall) => AnyAnswer | Promise<AnyAnswer>)
        : () => reply,
    );
  }

  /**
   * A failed request's answer.
   *
   * @param body a problem or a denial, or the page a proxy answers with. A failure Cove itself does
   *   not describe carries none.
   */
  function errorAnswer(
    status: 400 | 401 | 403 | 404 | 409 | 500 | 502 | 503,
    body?: Wire["refusal"] | string,
  ): RawAnswer {
    if (typeof body !== "object") return new RawAnswer(status, body ?? null, "text/html");
    // Cove writes its own denial as plain JSON, and a denial has no `type`.
    const mediaType = "type" in body ? "application/problem+json" : "application/json";
    return new RawAnswer(status, JSON.stringify(body), mediaType);
  }

  /** The calls sent to one route, in order. */
  function callsTo(method: string, route: string): HostCall[] {
    return hostCalls.filter((call) => call.method === method && call.route === route);
  }

  function resetHost(): void {
    scripted.clear();
    hostCalls.length = 0;
  }

  async function extensionFetch(path: string, init: RequestInit = {}): Promise<Response> {
    const url = new URL(path, "https://extension.invalid");
    const method = init.method ?? "GET";
    const route = url.pathname.startsWith(prefix)
      ? url.pathname.slice(prefix.length)
      : url.pathname;
    const body: unknown =
      typeof init.body === "string" && init.body !== "" ? JSON.parse(init.body) : undefined;
    const call: HostCall = { method, route, query: url.searchParams, body, signal: init.signal };
    hostCalls.push(call);

    const reply = scripted.get(`${method} ${route}`);
    if (reply === undefined) {
      throw new Error(`unscripted request: ${method} ${route}`);
    }
    const answer = await reply(call);
    // The generated client reads a reply by its Content-Type.
    return answer instanceof RawAnswer
      ? answer.respond()
      : new Response(JSON.stringify(answer), { headers: { "Content-Type": "application/json" } });
  }

  return { callsTo, errorAnswer, extensionFetch, hostCalls, onRoute, resetHost };
}
