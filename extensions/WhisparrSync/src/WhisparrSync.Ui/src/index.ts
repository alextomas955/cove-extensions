/**
 * Bundle entry. The default export is what the host loader reads, and every `components` key must
 * equal the C# manifest `componentName` it is advertised under (the manifest's AddSettingsSection
 * for the settings page, AddSlot for each detail page's action-row control): the host resolves one
 * to the other by exact string and renders nothing, with no error, when they differ. Every
 * `actionHandlers` key must equal the `handlerName` the matching action is registered under, by the
 * same rule.
 */
import type { ExtensionAction } from "@cove/host/api/types";
import type { ExtensionComponent } from "@cove/host/extensions/ExtensionComponentRegistry";
import type { ExtensionRuntimeRegistration } from "@cove/host/extensions/ExtensionRuntimeReconciler";
import type { ActionPayload } from "@cove-extensions/ui-shared";

// Imported for its effect: it registers the interceptor that turns a failed request from the
// generated client into an ApiError carrying the status, which every error branch reads.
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
 * What the host loader reads off an extension bundle, as the host declares it. Naming what this one
 * registers narrows both maps: a non-function value is what the loader answers with a TypeError that
 * fails the whole bundle. The payload is the one part Cove does not state; what a bulk action is
 * handed is `ActionPayload`.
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
