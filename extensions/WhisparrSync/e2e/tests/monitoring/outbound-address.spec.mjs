// The folder this product hands an instance, against a running pair whose mounts differ on purpose.
//
// One filesystem at two paths. `reflect-owned.spec.mjs` mounts the library's volume in the
// instance at Cove's own path, so a folder handed over unchanged resolves whether or not this
// product re-rooted anything. Here the instance mounts the same volume somewhere else, which is what
// a container deployment really looks like and what hides the defect: a path the instance cannot
// open lists nothing importable, and the run completes reporting no failure.
//
// What the evidence is. The instance's own file rows for the seeded entry. Not this product's
// answer, and not the line the run reports about itself.
//
// THE LIBRARY PATH THAT MAKES THE TWO ROOTS AGREE. Cove reaches the volume at /shared and the
// instance roots its catalogue at its own mount. /shared/media names the same directory as that
// root, so it is added as a Cove library path: the tail is taken below the library root the folder
// sits under, and a root a directory above produces a tail carrying a segment the instance's own
// root already holds. Until it is added no Cove library path agrees with the instance's root, so
// the setup check fails and the fixture is told not to wait for it.
//
// If this spec goes red, read the run log for a container-not-running line before debugging the
// product. A red end-to-end run in this repository is usually the Cove container dying rather than
// the code under test.
import { pollUntil } from "@cove-extensions/e2e/poll";
import { addCoveLibraryRoot } from "@cove-extensions/e2e/seed-media";
import { WHISPARR_DATA_MOUNT } from "@cove-extensions/e2e/whisparr";

import { expect, setUpForSync, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { ownedEntryHoldsFile, ownedFileRows } from "../../lib/whisparr-sync-fixtures.mjs";
import { fileRowsAfter, monitorStudio, pressReflectOwned } from "../../lib/reflect-owned-steps.mjs";
import { followJob, reportedLine } from "../../lib/steps.mjs";
import { treeNameOf } from "../../lib/tree-steps.mjs";

/** The volume as Cove reaches it, and the library path naming the instance's own catalogue root. */
const COVE_SHARED = "/shared";
const COVE_MEDIA_ROOT = `${COVE_SHARED}/media`;

/** What the installation declares before anything here writes to its configuration. */
const COVE_ROOTS = ["/data", "/data2", COVE_SHARED];

const GESTURE_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// The library's own volume, mounted in the instance at a path of the instance's own and the
// instance's catalogue rooted under it. Cove reaches the same volume at its own path.
test.use({ ownedMedia: true, instanceMount: WHISPARR_DATA_MOUNT, setupReady: false });

test("an instance mounting the library's volume elsewhere still ends up holding the file", async ({
  page,
  baseUrl,
  connected,
  isolatedCove,
}) => {
  const { api, instance, owned, run, studio, studioMonitored } = connected;

  await addCoveLibraryRoot(api, COVE_MEDIA_ROOT, COVE_ROOTS);
  await setUpForSync(api, isolatedCove);

  // The bound on the claim below, read off the instance. An entry already carrying a file would
  // make its rows after the run indistinguishable from its rows before it.
  expect(
    await ownedFileRows(instance, owned.entryId),
    "the seeded entry already holds a file, so a file found after the run would prove nothing",
  ).toEqual([]);

  await monitorStudio(page, baseUrl, studio, studioMonitored);
  const enqueued = await pressReflectOwned(page);
  const settled = await followJob(api, enqueued.jobId, "the reflect-owned run");

  const {
    settled: linked,
    value: linkedFiles,
    note,
  } = await fileRowsAfter(instance, owned.entryId);
  expect(
    linked,
    `the run reported "${String(reportedLine(settled))}" and the instance holds no file for the entry the library named; its file rows last read ${note}`,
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
});
