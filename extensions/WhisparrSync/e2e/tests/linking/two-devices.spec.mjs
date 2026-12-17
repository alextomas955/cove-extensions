// A library file that changes drive. A hard link cannot cross a filesystem, so the link made before
// the move keeps the old bytes on the first drive until the next run takes that name back.
//
// /data2 is a tmpfs mount. Two Docker named volumes share one host filesystem, so a move between
// them would be an ordinary rename. Only Cove mounts /data2, so Whisparr agrees no root there and
// no tree is built on it.
import { pollUntil } from "@cove-extensions/e2e/poll";

import { expect, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { fileOf, runLibrary } from "../../lib/steps.mjs";
import {
  changedLongAgo,
  distinctMediaUnder,
  identityOf,
  mediaUnder,
  namesIn,
  sharedBetweenBothProducts,
  TREE_FOLDER,
} from "../../lib/tree-steps.mjs";

/** The volume both containers reach, which the installation already declares as a library root. */
const COVE_SHARED = "/shared";

/** The installation's second library root, on a device of its own. */
const OTHER_DRIVE = "/data2";

const MOVED_TO = `${OTHER_DRIVE}/moved`;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({ ownedMedia: true });

test("a file that changes drive leaves a name behind, and that name is taken back with the bytes it was holding", async ({
  api,
  connected,
  isolatedCove,
}) => {
  const { owned } = connected;
  const cove = isolatedCove.container;

  // The mount is root-owned after the restart the install performs, so Cove cannot write to it.
  await sharedBetweenBothProducts(cove, OTHER_DRIVE);
  await cove.exec(["mkdir", "-p", MOVED_TO], { user: "root" });
  await sharedBetweenBothProducts(cove, MOVED_TO);

  const [here, there] = [await identityOf(cove, COVE_SHARED), await identityOf(cove, OTHER_DRIVE)];
  expect(
    here?.device === there?.device,
    `the premise did not hold: ${COVE_SHARED} and ${OTHER_DRIVE} are one device (${String(here?.device)}), so nothing below is a cross-drive move`,
  ).toBe(false);

  const entityFolder = `${COVE_SHARED}/${TREE_FOLDER}/${owned.registeredAs}`;

  await runLibrary(api, "the pass before the move");

  const linked = await namesIn(cove, entityFolder);
  expect(linked, `nothing was linked into ${entityFolder}`).toHaveLength(1);
  const before = await identityOf(cove, `${entityFolder}/${linked[0]}`);
  expect(before?.names, "the library's own name for the linked file is gone").toBe(2);

  // A run keeps a name whose file changed recently.
  const file = await fileOf(api, owned.video.id);
  await changedLongAgo(cove, file.path);

  const moving = await api.post("/api/files/move", {
    fileIds: [file.id],
    // Cove reads a destination without a trailing separator as a directory that does not exist.
    destinationPath: `${MOVED_TO}/`,
  });
  // A destination Cove will not write to answers success with nothing moved.
  expect(
    moving.json?.moved ?? 0,
    `the move onto the other drive moved nothing: ${String(moving.text).slice(0, 300)}`,
  ).toBe(1);

  // Cove updates its record of the file after the request has answered.
  const moved = await pollUntil(
    () => fileOf(api, owned.video.id),
    (one) => one.path.startsWith(`${OTHER_DRIVE}/`),
    { timeoutMs: 60_000, intervalMs: 1_000, label: "the library's own record of the move" },
  );
  const onTheOtherDrive = await identityOf(cove, moved.path);
  expect(
    onTheOtherDrive?.device,
    "the file did not change device, so this is not the journey this spec is about",
  ).not.toBe(before?.device);
  expect(
    (await identityOf(cove, `${entityFolder}/${linked[0]}`))?.names,
    "the name left behind is not the only one its file has, so nothing here can free any bytes",
  ).toBe(1);

  const heldBefore =
    (await distinctMediaUnder(cove, COVE_SHARED)) + (await distinctMediaUnder(cove, OTHER_DRIVE));

  await runLibrary(api, "the pass after the move");

  expect(
    await namesIn(cove, entityFolder),
    `the name on ${COVE_SHARED} is still there, holding every byte of the file that left`,
  ).toEqual([]);
  expect(
    (await distinctMediaUnder(cove, COVE_SHARED)) + (await distinctMediaUnder(cove, OTHER_DRIVE)),
    "the file that was left behind is still on disk, so nothing was freed",
  ).toBe(heldBefore - 1);
  expect(
    await mediaUnder(cove, OTHER_DRIVE),
    `the library's own copy went with the name that was taken back`,
  ).toContain(moved.path);
});
