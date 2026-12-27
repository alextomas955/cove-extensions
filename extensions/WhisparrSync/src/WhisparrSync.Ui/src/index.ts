/**
 * Bundle entry. The default export is what the host loader reads, and every `components` key must
 * equal the C# manifest `componentName` it is advertised under (the manifest's AddSettingsSection
 * for the settings page, AddSlot for each detail page's action-row control): the host resolves one
 * to the other by exact string and renders nothing, with no error, when they differ. Every
 * `actionHandlers` key must equal the `handlerName` the matching action is registered under, by the
 * same rule.
 */
import type { ExtensionModule } from "@cove-extensions/ui-shared";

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
