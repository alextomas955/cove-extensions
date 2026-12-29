/**
 * A stand-in for Cove's `extensionFetch`. Each UI makes one in `src/common/lib/testHost.ts`, and
 * its tests resolve `@cove/runtime/api` to that module. A request that no test scripted is refused.
 */

/** As the wire generator writes it to `routes.gen.ts`. */
interface AnyRoute {
  readonly method: string;
  readonly path: string;
  readonly answer: unknown;
}

type Segment<PathSegment extends string> = PathSegment extends `{${string}}` ? string : PathSegment;

// One segment at a time, because `${string}` in a template also takes a "/".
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
 * `never` where the server has no such route. For a union of paths, the answer that every one of
 * them can give: a conditional type infers that intersection from a parameter position.
 */
export type AnswerOf<Route extends AnyRoute, M extends Route["method"], Given extends string> = (
  Given extends unknown ? (answer: AnswerOn<Route, M, Given>) => void : never
) extends (answer: infer Every) => void
  ? Every
  : never;

/** The route is relative to the extension's prefix. */
export interface HostCall {
  readonly method: string;
  readonly route: string;
  readonly query: URLSearchParams;
  readonly body: unknown;
  readonly signal: AbortSignal | null | undefined;
}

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

export type RouteAnswer<Route extends AnyRoute, M extends Route["method"], Given extends string> =
  AnswerOf<Route, M, Given> | RawAnswer;

type Reply<Answer> = Answer | ((call: HostCall) => Answer | Promise<Answer>);

// `never` for a route the server does not have, because a reply that never answers has no value to
// check.
type RouteReply<Route extends AnyRoute, M extends Route["method"], Given extends string> = [
  AnswerOf<Route, M, Given>,
] extends [never]
  ? never
  : Reply<RouteAnswer<Route, M, Given>>;

export function truncatedAnswer(status: 200 | 202 = 200): RawAnswer {
  return new RawAnswer(status, "{", "application/json");
}

/** Cove's own page, which it answers with status 200 where it has no such route. */
export function webPageAnswer(): RawAnswer {
  return new RawAnswer(200, "<!doctype html><title>Cove</title>", "text/html");
}

export const neverAnswers = (): Promise<never> => new Promise(() => undefined);

export function createTestHost<Wire extends { route: AnyRoute; refusal: object }>(
  extensionId: string,
) {
  type Route = Wire["route"];
  type AnyAnswer = Route["answer"] | RawAnswer;

  const prefix = `/api/extensions/${extensionId}/`;
  const scripted = new Map<string, (call: HostCall) => AnyAnswer | Promise<AnyAnswer>>();

  const hostCalls: HostCall[] = [];

  /** @param route the path after the extension's own prefix, with no query */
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

  /** @param body a problem or a denial, or the page a proxy answers with */
  function errorAnswer(
    status: 400 | 401 | 403 | 404 | 409 | 500 | 502 | 503,
    body?: Wire["refusal"] | string,
  ): RawAnswer {
    if (typeof body !== "object") return new RawAnswer(status, body ?? null, "text/html");
    // A denial that Cove writes is plain JSON, and has no `type`.
    const mediaType = "type" in body ? "application/problem+json" : "application/json";
    return new RawAnswer(status, JSON.stringify(body), mediaType);
  }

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
