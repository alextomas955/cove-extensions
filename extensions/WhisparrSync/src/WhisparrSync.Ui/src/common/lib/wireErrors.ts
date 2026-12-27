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

/** A refusal whose problem body names a code, the stable token the route declares. */
export class ProblemError extends ApiError {
  readonly code: string;

  constructor(status: number, body: string, path: string, code: string) {
    super(status, body, path);
    this.code = code;
    this.name = "ProblemError";
  }
}

/**
 * The code the thrown body names, or null. A refusal the Cove host wrote, or one a proxy wrote,
 * carries no code, and neither does a route that answers with no body.
 */
function codeIn(error: unknown): string | null {
  if (typeof error !== "object" || error === null || !("code" in error)) return null;
  return typeof error.code === "string" ? error.code : null;
}

client.interceptors.error.use(
  hostErrorInterceptor((thrown, status, text, path) => {
    const code = codeIn(thrown);
    return code === null ? null : new ProblemError(status, text, path, code);
  }),
);

/** Whether Cove answered that it did not take the request. A server that broke down says neither. */
export function isRefusal(error: unknown): boolean {
  return error instanceof ApiError && error.status < 500;
}

/**
 * Whether Cove refused the request for want of a permission. Reading again needs the same
 * permission, so a surface offers no retry for it.
 */
export function isPermissionRefusal(error: unknown): boolean {
  return error instanceof ApiError && error.status === 403;
}

/** Whether the server refused a press because Whisparr did not answer the setup check. */
export function isUnreachableRefusal(error: unknown): boolean {
  return error instanceof ProblemError && error.code === "WHISPARR_UNREACHABLE";
}

/** Whether the server refused a press because a setup check failed after the control last read it. */
export function isSetupRefusal(error: unknown): boolean {
  return (
    isUnreachableRefusal(error) ||
    (error instanceof ProblemError && error.code === "SETUP_INCOMPLETE")
  );
}

/**
 * A query's `retry`: once, as Cove's own client retries, but never a permission refusal, which
 * would only be refused again and hold back the sentence that says why. Cove's default also skips a
 * timed-out request; an extension request has no timeout unless it sets one.
 */
export function retryUnlessRefused(failureCount: number, error: unknown): boolean {
  return failureCount < 1 && !isPermissionRefusal(error);
}
