/**
 * Bundle entry. Every `components` key must equal the `componentName` in the C# manifest, and every
 * `actionHandlers` key the `handlerName` its action is registered under. Cove matches them by exact
 * string and renders nothing, with no error, where they differ.
 */
import type { ExtensionAction } from "@cove/host/api/types";
import type { ExtensionComponent } from "@cove/host/extensions/ExtensionComponentRegistry";
import type { ExtensionRuntimeRegistration } from "@cove/host/extensions/ExtensionRuntimeReconciler";
import type { ActionPayload } from "@cove-extensions/ui-shared";

// Imported for its effect: it registers the interceptor that every error branch relies on.
import "./common/lib/wireErrors";
import { WhisparrSyncPage } from "./settings/WhisparrSyncPage";
import { WhisparrPerformerActions, WhisparrStudioActions } from "./monitoring/EntityMonitorButton";
import { monitorSelected } from "./monitoring/bulkMonitor";
import { WhisparrPerformerMissingTab, WhisparrStudioMissingTab } from "./missing/MissingTab";
import { WhisparrLibraryToggle } from "./library/WhisparrLibraryToggle";
import {
  WhisparrPerformerCardBadge,
  WhisparrStudioCardBadge,
  WhisparrVideoCardBadge,
} from "./library/CardStatusBadge";
import {
  WhisparrPerformerLibraryRow,
  WhisparrStudioLibraryRow,
  WhisparrVideoLibraryRow,
} from "./library/LibraryStatusRow";
import { WhisparrSceneTab } from "./scene/WhisparrSceneTab";
import { sceneBatchSelected } from "./scene/sceneBatch";
import { WhisparrDashboardWidget } from "./settings/WhisparrDashboardWidget";

/**
 * Naming what this bundle registers narrows both maps: Cove's loader fails the whole bundle on a
 * value that is not a function. Cove does not state the payload of a bulk action, which is
 * `ActionPayload`.
 */
type ExtensionModule = ExtensionRuntimeRegistration<
  ExtensionComponent,
  (action: ExtensionAction, payload: ActionPayload) => unknown
>;

export default {
  components: {
    WhisparrSyncPage,
    WhisparrStudioActions,
    WhisparrPerformerActions,
    WhisparrStudioMissingTab,
    WhisparrPerformerMissingTab,
    WhisparrLibraryToggle,
    WhisparrStudioCardBadge,
    WhisparrPerformerCardBadge,
    WhisparrVideoCardBadge,
    WhisparrVideoLibraryRow,
    WhisparrStudioLibraryRow,
    WhisparrPerformerLibraryRow,
    WhisparrSceneTab,
    WhisparrDashboardWidget,
  },
  actionHandlers: {
    whisparrMonitorSelected: monitorSelected,
    whisparrSceneBatch: sceneBatchSelected,
  },
} satisfies ExtensionModule;
