import { isRefusal } from "@cove-extensions/ui-shared/extensionRequest";

import {
  isPermissionRefusal,
  isSetupRefusal,
  isUnreachableRefusal,
  needsConfigure,
  needsFilesDelete,
} from "./wireErrors";

export type Press<TSent, TAnswer> =
  | { readonly kind: "atRest" }
  | { readonly kind: "inFlight"; readonly sent: TSent }
  /**
   * No answer came, or an error with no reason the user can act on. `notTaken` is true where that
   * error still says that Cove did not take the press.
   */
  | { readonly kind: "unanswered"; readonly sent: TSent; readonly notTaken: boolean }
  /** Cove did not take the press: a setup check fails, or the account lacks a permission. */
  | {
      readonly kind: "refused";
      readonly sent: TSent;
      readonly by:
        "setup" | "unreachable" | "usePermission" | "configurePermission" | "filesDeletePermission";
    }
  | { readonly kind: "answered"; readonly sent: TSent; readonly answer: TAnswer };

export type FailedPress<TSent> = Extract<
  Press<TSent, unknown>,
  { readonly kind: "unanswered" | "refused" }
>;

export type LastMutation<TSent, TAnswer> =
  | { readonly status: "idle" }
  | { readonly status: "pending"; readonly variables: TSent }
  | { readonly status: "error"; readonly variables: TSent; readonly error: unknown }
  | { readonly status: "success"; readonly variables: TSent; readonly data: TAnswer };

export function pressOf<TSent, TAnswer>(
  mutation: LastMutation<TSent, TAnswer>,
): Press<TSent, TAnswer> {
  switch (mutation.status) {
    case "idle":
      return { kind: "atRest" };
    case "pending":
      return { kind: "inFlight", sent: mutation.variables };
    case "success":
      return { kind: "answered", sent: mutation.variables, answer: mutation.data };
    case "error":
      return failedPressOf(mutation.variables, mutation.error);
  }
}

export function failedPressOf<TSent>(sent: TSent, error: unknown): FailedPress<TSent> {
  if (isPermissionRefusal(error)) {
    return { kind: "refused", sent, by: permissionMissing(error) };
  }
  if (isUnreachableRefusal(error)) return { kind: "refused", sent, by: "unreachable" };
  if (isSetupRefusal(error)) return { kind: "refused", sent, by: "setup" };
  return { kind: "unanswered", sent, notTaken: isRefusal(error) };
}

function permissionMissing(
  error: unknown,
): Extract<FailedPress<unknown>, { kind: "refused" }>["by"] {
  if (needsConfigure(error)) return "configurePermission";
  return needsFilesDelete(error) ? "filesDeletePermission" : "usePermission";
}
