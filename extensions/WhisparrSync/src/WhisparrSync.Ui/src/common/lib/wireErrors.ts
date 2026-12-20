/**
 * Registers the shared error interceptor over this extension's generated client, so a refusal
 * reaches a `catch` as an `ApiError` carrying the status the server sent, or as a
 * {@link ProblemError} when its problem body names a code. A job that is gone is a 404 and a
 * refused selection is a 400, and both read as an ordinary failure without the status.
 *
 * Registered by importing this module for its effect, from the bundle entry, so it is in place
 * before any surface renders.
 */
import { ApiError, hostErrorInterceptor } from "@cove-extensions/ui-shared/extensionRequest";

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

client.interceptors.error.use(
  hostErrorInterceptor((thrown, status, text, path) => {
    const problem = problemIn(thrown);
    return problem === null ? null : new ProblemError(status, text, path, problem);
  }),
);

/**
 * Whether Cove refused the request for want of a permission. Reading again needs the same
 * permission, so a surface offers no retry for it.
 */
export function isPermissionRefusal(error: unknown): boolean {
  return error instanceof ApiError && error.status === 403;
}

/**
 * A query's `retry`: once, as Cove's own client retries, but never a permission refusal, which
 * would only be refused again and hold back the sentence that says why. Cove's default also skips a
 * timed-out request; an extension request has no timeout unless it sets one.
 */
export function retryUnlessRefused(failureCount: number, error: unknown): boolean {
  return failureCount < 1 && !isPermissionRefusal(error);
}
