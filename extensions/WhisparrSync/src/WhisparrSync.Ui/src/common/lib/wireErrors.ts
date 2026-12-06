/**
 * Turns a refused request from the generated client into this extension's {@link ApiError}.
 *
 * The client throws the parsed response body and nothing else, so the status is lost exactly where
 * the code needs it: a job that is gone is a 404 and a refused selection is a 400, and both read as
 * an ordinary failure without it. A body that parsed to nothing is thrown as a bare object, which is
 * not an Error at all and reaches a `catch` as "[object Object]".
 *
 * The interceptor is handed the Response the throw came from, which is where the status still is.
 *
 * The client runs the whole request in one `try`, so a failure reading a reply the server already
 * sent arrives here the same way a refusal does, with the ok Response beside it. The two are told
 * apart below, because nothing downstream could tell them apart afterwards.
 *
 * Registered by importing this module for its effect, from the bundle entry, so it is in place
 * before any surface renders.
 */
import { ApiError } from "@cove-extensions/ui-shared/extensionRequest";

import { client } from "../../wire/client.gen";
import type { ExtensionProblemDetails } from "../../wire";

/**
 * A refusal whose problem body names a code, kept so a caller can branch on it.
 *
 * `code` is the stable token the route declares, and `max` the bound a cap refusal exceeded, which
 * is what lets a bulk action tell the user how many it can take.
 */
export class ProblemError extends ApiError {
  readonly code: string;
  readonly max: number | null;

  constructor(status: number, body: string, path: string, problem: ExtensionProblemDetails) {
    super(status, body, path);
    this.code = problem.code;
    this.max = problem.max ?? null;
    this.name = "ProblemError";
  }
}

/**
 * The thrown body as a problem naming a code, or null. A refusal the Cove host wrote, or one a proxy
 * wrote, carries no code, and neither does a route that answers with no body.
 */
function problemIn(error: unknown): ExtensionProblemDetails | null {
  if (typeof error !== "object" || error === null || !("code" in error)) return null;
  if (typeof error.code !== "string") return null;
  const max = "max" in error && typeof error.max === "number" ? error.max : null;
  return { code: error.code, max };
}

/**
 * The members a refusal may carry for a reader.
 *
 * `detail` and `title` are RFC 9457 and neither is mandatory. `message` is the Cove host's own
 * spelling: its authorization middleware refuses a request before the extension is reached and
 * writes a plain JSON body, not a problem document.
 */
interface ProblemText {
  detail?: unknown;
  title?: unknown;
  message?: unknown;
}

/**
 * What a failure says to the person who caused it.
 *
 * A problem body states its own occurrence in `detail` and its kind in `title`, both written to be
 * read. Serializing the envelope instead puts the type URI, the status and the machine token on
 * screen around the one sentence meant for them. A refusal the Cove host wrote before the extension
 * was reached carries `message` instead. Anything else falls back to whatever it did send.
 */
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

/**
 * The route the failure came from, in the spelling {@link ApiError} documents.
 *
 * A Response carries an absolute url, or an empty one when it was constructed rather than fetched.
 * Parsing is therefore attempted rather than assumed: a throw here would replace the server's own
 * reason with a URL complaint, which is the one thing this interceptor exists to prevent.
 */
function pathOf(response: Response): string {
  try {
    return new URL(response.url).pathname;
  } catch {
    return response.url;
  }
}

client.interceptors.error.use((error, response) => {
  // No response means the request never completed - a network failure or an abort - and the thrown
  // value is already the reason. An ApiError there would claim a status the server never sent.
  if (!response) return error;

  // The server answered and the client then failed reading the reply: the body did not parse, or it
  // stopped arriving part way. The route ran, so its side effect has happened, and only the account
  // of it was lost. An ApiError here would hand that 200 to the branches that read a status as the
  // server's verdict on work it declined to do, which would report a completed rename or undo as
  // one that changed nothing.
  //
  // The route is not named here. Every branch that renders one of these already says which
  // operation it was waiting on, and a Response the client built rather than fetched carries an
  // empty url, which would leave a gap in the sentence where the route should be.
  if (response.ok) {
    return new Error(`the server's reply could not be read: ${readable(error)}`);
  }

  const text = readable(error) || response.statusText;
  const problem = problemIn(error);
  return problem
    ? new ProblemError(response.status, text, pathOf(response), problem)
    : new ApiError(response.status, text, pathOf(response));
});
