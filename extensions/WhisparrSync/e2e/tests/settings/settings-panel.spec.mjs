// The settings tab this extension contributes, asserted against a live Cove.
//
// The subject is a SENTENCE the panel itself draws, never the extension's name. The host draws the tab
// header from the manifest, so a name assertion passes just as happily against a bundle that never
// loaded; this sentence exists only inside the component this extension ships, and reaching it means
// the host resolved the manifest's componentName to the bundle's component-map key.
//
// Deliberately a field's helper line rather than the connection result: this spec starts no Whisparr,
// so it stays the cheap check that the bundle mounted at all. What the panel DOES is connect.spec.mjs.
import { test } from "../../lib/whisparr-sync-fixtures.mjs";
import { SETTINGS_PAGE_PATH, SETTINGS_PANEL_SENTENCE } from "../../lib/contract.mjs";
import { visit } from "../../lib/steps.mjs";

// Each navigation's own wait. It has to cover a cold container serving the extension bundle for the
// first time under a loaded runner, which is slow rather than broken and raises no signal to wait on.
const ATTEMPT_BUDGET_MS = 60_000;

// `@smoke` - part of the selection host-configuration.spec.mjs explains.
test(
  "the settings tab renders this extension's own panel",
  { tag: "@smoke" },
  async ({ page, baseUrl }) => {
    // The path is not one of the host's own routes. The host carries the unknown key only until it
    // finishes loading extensions, then resolves it against the settings tabs that load produced - and
    // answers a load that produced none by switching to its first built-in tab and rewriting the
    // address to match. Nothing after that rewrite can reach this panel, because the address no longer
    // names the extension. Only a fresh navigation recovers it.
    await visit(
      page,
      baseUrl,
      SETTINGS_PAGE_PATH,
      page.getByText(SETTINGS_PANEL_SENTENCE, { exact: true }),
      "the settings panel",
      { budgetMs: ATTEMPT_BUDGET_MS },
    );
  },
);
