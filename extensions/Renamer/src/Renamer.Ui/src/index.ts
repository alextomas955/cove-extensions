/** `RenamerPage` and `renamerSelected` must equal the names in the C# manifest. */
import type { ExtensionModule } from "@cove-extensions/ui-shared";

// Imported for its effect: it registers the error interceptor.
import "./common/lib/wireErrors";
import { RenamePage } from "./settings/RenamePage";
import { renameSelected } from "./rename-action/renameSelected";

export default {
  components: { RenamerPage: RenamePage },
  actionHandlers: { renamerSelected: renameSelected },
} satisfies ExtensionModule;
