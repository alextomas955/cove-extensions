/**
 * Registers the shared error interceptor over this extension's generated client. The bundle entry
 * imports this module for that effect, so it is in place before any surface renders.
 */
import { ApiError, hostErrorInterceptor } from "@cove-extensions/ui-shared/extensionRequest";

import { client } from "../../wire/client.gen";

/** A refusal whose body names a code, the stable token the route declares. */
export class ProblemError extends ApiError {
  readonly code: string;

  constructor(status: number, body: string, path: string, code: string) {
    super(status, body, path);
    this.code = code;
    this.name = "ProblemError";
  }
}

/** Null for a page a proxy wrote and for an answer with no body. */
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

/** Reading again needs the same permission, so a surface offers no retry for it. */
export function isPermissionRefusal(error: unknown): boolean {
  return error instanceof ApiError && error.status === 403;
}

/** Whether the permission that Cove refused for is the one the settings page needs. */
export function needsConfigure(error: unknown): boolean {
  return error instanceof ApiError && error.body.includes("extensions.configure");
}

/** Whether the server refused a press because Whisparr did not answer the setup check. */
export function isUnreachableRefusal(error: unknown): boolean {
  return error instanceof ProblemError && error.code === "WHISPARR_UNREACHABLE";
}

/** Whether the server refused a press because Whisparr is too old for this extension. */
export function isTooOldRefusal(error: unknown): boolean {
  return error instanceof ProblemError && error.code === "WHISPARR_TOO_OLD";
}

/** Whether a setup check failed after the control last read it. */
export function isSetupRefusal(error: unknown): boolean {
  return (
    isUnreachableRefusal(error) ||
    isTooOldRefusal(error) ||
    (error instanceof ProblemError && error.code === "SETUP_INCOMPLETE")
  );
}

/**
 * Once, as Cove's own client retries, but never a permission refusal, which would only be refused
 * again.
 */
export function retryUnlessRefused(failureCount: number, error: unknown): boolean {
  return failureCount < 1 && !isPermissionRefusal(error);
}
