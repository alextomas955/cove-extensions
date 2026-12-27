// Reads and changes the folder this extension builds for an entity, and the library it was built over,
// through a shell. The ignore file at the tree's root hides it from Cove.
//
// Files are compared by identity rather than by name: a second name for one file and a second copy of
// it look alike in a listing.
import { COVE_SHARED, OTHER_DRIVE } from "./contract.mjs";

/**
 * What the folder at the top of a library root holding this extension's tree is called. Transcribed,
 * because a spec reading it off the product would find whatever the product built.
 */
export const TREE_FOLDER = ".wsync";

/**
 * The file at a tree root that keeps the host's scan out of the tree. The setup check writes it
 * before any run, so a tree root no run has built holds this file alone.
 */
export const IGNORE_FILE = ".coveignore";

/** Runs one shell line in a container and answers its output, refusing a non-zero exit. */
async function shell(container, line) {
  const ran = await container.exec(["sh", "-c", line], { user: "root" });
  if (ran.exitCode !== 0) {
    throw new Error(`tree-steps: \`${line}\` exited ${String(ran.exitCode)}: ${ran.output.trim()}`);
  }
  return ran.output;
}

/**
 * Lets both products write the library root they share, and the files under it.
 *
 * The instance owns what it imports and Cove builds the tree, so both write the same volume. The
 * files need it as much as the root does: `fs.protected_hardlinks` refuses a second name for a file
 * to anyone who neither owns it nor can write it.
 */
export async function sharedBetweenBothProducts(container, root) {
  await shell(container, `chmod -R a+rwX '${root}'`);
}

/**
 * Lets Cove write the library root on its other drive, which a restart of Cove leaves to root, and
 * refuses a drive that is the same filesystem as the shared root.
 */
export async function openOtherDrive(container) {
  await sharedBetweenBothProducts(container, OTHER_DRIVE);
  const { device } = await identityOf(container, OTHER_DRIVE);
  if (device === (await identityOf(container, COVE_SHARED)).device) {
    throw new Error(
      `tree-steps: ${COVE_SHARED} and ${OTHER_DRIVE} are one filesystem, device ${device}`,
    );
  }
}

/** Renames `path` to `to`, as a reader or the Renamer does within one drive. */
export async function renameOnDisk(container, path, to) {
  await shell(container, `mv '${path}' '${to}'`);
}

/** Takes the name at `path` away, as a reader deleting a file does. */
export async function removeOnDisk(container, path) {
  await shell(container, `rm -f '${path}'`);
}

/** Puts `path`'s last-changed time far enough back that no settle window can cover it. */
export async function changedLongAgo(container, path) {
  await shell(container, `touch -d '2020-01-01 00:00:00' '${path}'`);
}

/**
 * Leaves a file in `folder` under a name nothing derived from the file, as a refused arrival does.
 * Its last-changed time is put well back, so what keeps it is the name rather than the clock.
 */
export async function leaveAFileIn(container, folder, name) {
  const path = `${folder}/${name}`;
  await shell(container, `head -c 65536 /dev/urandom > '${path}'`);
  await changedLongAgo(container, path);
  return path;
}

/** The names directly inside `folder`, or an empty list where nothing is there. */
export async function namesIn(container, folder) {
  const listed = await shell(container, `ls -1A '${folder}' 2>/dev/null || true`);
  return listed
    .split("\n")
    .map((name) => name.trim())
    .filter((name) => name.length > 0);
}

/** What one path is: the device it is on, its number there, and how many names it has. */
export async function identityOf(container, path) {
  const read = await shell(container, `stat -c '%d %i %h' '${path}' 2>/dev/null || echo absent`);
  const line = read.trim();
  if (line === "absent") return null;

  const [device, number, names] = line.split(/\s+/);
  return { device, number, names: Number(names) };
}

/**
 * What this extension calls a link to the file `identity` describes: the volume and the file number
 * in hexadecimal. Transcribed from the rule the product writes by.
 */
export function linkNameOf(identity, extension) {
  return `${BigInt(identity.device).toString(16)}-${BigInt(identity.number).toString(16)}${extension}`;
}

/** What the ignore file at `treeRoot` says, or null where there is none. */
export async function ignoreFileIn(container, treeRoot) {
  const read = await shell(
    container,
    `cat '${treeRoot}/${IGNORE_FILE}' 2>/dev/null || echo __absent__`,
  );
  const text = read.trim();
  return text === "__absent__" ? null : text;
}

/**
 * How many distinct media files sit under `root`, counted by identity. A hard link raises the count
 * of names and leaves this one, so it shows whether anything was copied.
 */
export async function distinctMediaUnder(container, root) {
  const counted = await shell(
    container,
    String.raw`find '${root}' -type f -name '*.mp4' -printf '%i\n' 2>/dev/null | sort -u | wc -l`,
  );
  return Number(counted.trim());
}

/** Every media path under `root`. */
export async function mediaUnder(container, root) {
  const listed = await shell(
    container,
    `find '${root}' -type f -name '*.mp4' 2>/dev/null | sort || true`,
  );
  return listed
    .split("\n")
    .map((path) => path.trim())
    .filter((path) => path.length > 0);
}

/** Every media path under `root` that Cove's own scan can see: nothing in a hidden folder. */
export const libraryMediaUnder = async (container, root) =>
  (await mediaUnder(container, root)).filter((path) => !path.includes("/."));

/**
 * The name the tree gives the library file under `root` whose path carries `marker`, which is the
 * name the instance's file row carries.
 */
export async function treeNameOf(container, root, marker) {
  const libraryFile = (await mediaUnder(container, root)).find(
    (path) => path.includes(marker) && !path.includes(`/${TREE_FOLDER}/`),
  );
  const identity = libraryFile === undefined ? null : await identityOf(container, libraryFile);
  if (identity === null) {
    throw new Error(`tree-steps: no library file under ${root} carries ${marker}`);
  }
  return linkNameOf(identity, ".mp4");
}
