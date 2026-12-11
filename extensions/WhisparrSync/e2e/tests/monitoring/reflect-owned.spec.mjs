// Handing the instance a file the library already holds, from the menu. The fixture starts the
// instance, seeds the catalogue and places the owned file under the scene's entry.
//
// One filesystem at one path. The verb hands the instance a folder the LIBRARY names, so an instance
// mounting Cove's volume anywhere else is handed a path it cannot read: it links nothing and the run
// still completes reporting no failure. The fixture's `ownedMedia` option is what arranges that.
//
// What the evidence is. The instance's own file rows, never this product's answer and never the line
// the run reports about itself. "0 linked, 0 refused" satisfies the line, so a spec resting on it
// passes a run that handed over nothing.
//
// If this spec goes red, read the run log for a container-not-running line before debugging the UI.
// A red end-to-end run in this repository is usually the Cove container dying rather than the page
// under test.
import { pollUntil } from "@cove-extensions/e2e/poll";

import { expect, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { fileRowsAfter, monitorStudio, pressReflectOwned } from "../../lib/reflect-owned-steps.mjs";
import { followJob, monitoredMenu, reportedLine } from "../../lib/steps.mjs";
import { treeNameOf } from "../../lib/tree-steps.mjs";
import { ownedEntryHoldsFile, ownedFileRows } from "../../lib/whisparr-sync-fixtures.mjs";

const GESTURE_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// An owned file under the instance's catalogue root, which is what this verb hands over.
test.use({ ownedMedia: true });

test("the menu hands the instance a file the library holds", async ({
  page,
  baseUrl,
  connected,
  isolatedCove,
}) => {
  const { api, instance, owned, run, studio, studioMonitored } = connected;

  // The bound on the claim below, read off the instance rather than assumed. An entry already
  // carrying a file would make its rows after the run indistinguishable from its rows before it.
  expect(
    await ownedFileRows(instance, owned.entryId),
    "the seeded entry already holds a file, so a file found after the run would prove nothing",
  ).toEqual([]);

  // The verb is offered only on an entity the instance already monitors, so the monitoring
  // gesture comes first.
  await monitorStudio(page, baseUrl, studio, studioMonitored);

  const reflectOn = await pressReflectOwned(page);

  // The gesture enqueues and answers; the linking happens in the run it started. So the answer
  // says only that the run was accepted, and what it did is read off the instance once it is
  // done.
  const reflectRun = await followJob(api, reflectOn.jobId, "the reflect-owned run");
  expect(
    reportedLine(reflectRun, /\d+ recorded by Whisparr, \d+ refused/),
    `the run completed and reported no line saying what it linked. A run that reports nothing tells a reader neither what it attached nor that it attached nothing. The whole status was ${JSON.stringify(reflectRun)}`,
  ).toBeTruthy();

  const {
    settled: linked,
    value: linkedFiles,
    note: linkedNote,
  } = await fileRowsAfter(instance, owned.entryId);
  expect(
    linked,
    `the run reported "${String(reportedLine(reflectRun, /\d+ recorded by Whisparr, \d+ refused/))}" and the instance holds no file for the entry the library named; its file rows last read ${linkedNote}`,
  ).toBe(true);
  const paths = linkedFiles.map((row) => String(row.relativePath ?? row.path));
  const treeName = await treeNameOf(isolatedCove.container, isolatedCove.sharedPath, run);
  expect(
    paths.filter((path) => path.split("/").pop() === treeName).length,
    `the instance holds ${String(paths.length)} file(s) for the entry, none of them ${treeName}, the tree's name for the one file the library named: ${paths.join(", ")}`,
  ).toBe(1);

  // The entry's own state and its file rows are separate facts: a file can be registered and
  // attached to nothing, which leaves the entry still reading as one the instance holds none for.
  await pollUntil(
    () => ownedEntryHoldsFile(instance, owned.entryId),
    (holds) => holds === true,
    {
      timeoutMs: GESTURE_BUDGET_MS,
      intervalMs: 2_000,
      label: "the instance's own catalogue entry reads as holding a file",
    },
  );

  // The menu is still open, which is the product's own rule rather than an accident: every row
  // disables until the state has been read back, so what a reader sees next is what the instance
  // answered instead of the menu they pressed disappearing before anything changed.
  await expect(
    monitoredMenu(page),
    "the menu closed itself over the action, so a reader loses the rows before the state they pressed for has been read back",
  ).toBeVisible();
});
