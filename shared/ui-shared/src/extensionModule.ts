import type { ExtensionAction } from "@cove/host/api/types";
import type { ExtensionComponent } from "@cove/host/extensions/ExtensionComponentRegistry";
import type { ExtensionRuntimeRegistration } from "@cove/host/extensions/ExtensionRuntimeReconciler";

import type { ActionPayload } from "./actions";

/**
 * What the host loader reads off an extension bundle, as the host declares it.
 *
 * `ExtensionRuntimeRegistration` defaults both maps to `unknown`, which is what the loader accepts
 * from any bundle. Naming what a bundle registers narrows them: a non-function value is what the
 * loader answers with a TypeError that fails the whole bundle.
 *
 * The payload is the one part Cove does not state. Its handler type takes `Record<string, unknown>`;
 * what a bulk action is actually handed is `ActionPayload`.
 */
export type ExtensionModule = ExtensionRuntimeRegistration<
  ExtensionComponent,
  (action: ExtensionAction, payload: ActionPayload) => unknown
>;
