// The settings tab renders this extension's own panel. The host draws the tab header from the
// manifest, so only a sentence the panel itself draws shows that the bundle loaded.
import { test } from "../../lib/whisparr-sync-fixtures.mjs";
import { SETTINGS_PAGE_PATH, SETTINGS_PANEL_SENTENCE } from "../../lib/contract.mjs";
import { visit } from "../../lib/steps.mjs";

// `@smoke` - part of the selection host-configuration.spec.mjs explains.
test(
  "the settings tab renders this extension's own panel",
  { tag: "@smoke" },
  async ({ page, baseUrl }) => {
    await visit(
      page,
      baseUrl,
      SETTINGS_PAGE_PATH,
      page.getByText(SETTINGS_PANEL_SENTENCE, { exact: true }),
      "the settings panel",
    );
  },
);
