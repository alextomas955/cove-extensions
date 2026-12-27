import type { ExtensionAction } from "@cove/host/api/types";
import type { ExtensionComponent } from "@cove/host/extensions/ExtensionComponentRegistry";
import type { ExtensionRuntimeRegistration } from "@cove/host/extensions/ExtensionRuntimeReconciler";

import type { ActionPayload } from "./actions";

/**
 * What Cove's loader reads off a bundle. Cove leaves both types open, and refuses the whole bundle
 * when a value in either map is not a function.
 */
export type ExtensionModule = ExtensionRuntimeRegistration<
  ExtensionComponent,
  (action: ExtensionAction, payload: ActionPayload) => unknown
>;
