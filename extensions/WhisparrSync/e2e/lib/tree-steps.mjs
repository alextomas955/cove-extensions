// Reads and changes, through a shell, the link tree this extension builds in a library. Files are
// compared by identity, because a hard link and a copy look alike in a listing.
import { COVE_SHARED, OTHER_DRIVE } from "./contract.mjs";

/**
 * The folder at the top of a library root that holds the tree. Written out by hand, so that a spec
 * does not accept whatever the product built.
 */
export const TREE_FOLDER = ".wsync";

/**
 * Keeps Cove's scan out of the tree. The setup check writes it, so a tree that no run has built
 * holds this file alone.
 */
export const IGNORE_FILE = ".coveignore";

/** Throws on a non-zero exit. */
async function shell(container, line) {
  const ran = await container.exec(["sh", "-c", line], { user: "root" });
  if (ran.exitCode !== 0) {
    throw new Error(`tree-steps: \`${line}\` exited ${String(ran.exitCode)}: ${ran.output.trim()}`);
  }
  return ran.output;
}

/**
 * Lets both products write a library root they share, and its files. `fs.protected_hardlinks`
 * refuses a hard link to a file that the linking user neither owns nor can write.
 */
export async function sharedBetweenBothProducts(container, root) {
  await shell(container, `chmod -R a+rwX '${root}'`);
}

/**
 * Lets Cove write its other drive, which a restart of Cove leaves to root. Throws when that drive
 * and the shared root are one filesystem.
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

export async function renameOnDisk(container, path, to) {
  await shell(container, `mv '${path}' '${to}'`);
}

/** Gives the file a second name in `folder`, which is made where it is absent. */
export async function nameAgain(container, path, folder) {
  await shell(container, `mkdir -p '${folder}' && ln '${path}' '${folder}/'`);
}

export async function removeOnDisk(container, path) {
  await shell(container, `rm -f '${path}'`);
}

/** Dates the file back beyond any settle window. */
export async function changedLongAgo(container, path) {
  await shell(container, `touch -d '2020-01-01 00:00:00' '${path}'`);
}

/**
 * Leaves a file whose name is not one the extension gives, as a refused arrival does. It is dated
 * back, so that its name and not its age is what keeps it.
 */
export async function leaveAFileIn(container, folder, name) {
  const path = `${folder}/${name}`;
  await shell(container, `head -c 65536 /dev/urandom > '${path}'`);
  await changedLongAgo(container, path);
  return path;
}

/** An empty list when the folder is absent. */
export async function namesIn(container, folder) {
  const listed = await shell(container, `ls -1A '${folder}' 2>/dev/null || true`);
  return listed
    .split("\n")
    .map((name) => name.trim())
    .filter((name) => name.length > 0);
}

/** The device, the file number and the count of names of `path`, or null when it is absent. */
export async function identityOf(container, path) {
  const read = await shell(container, `stat -c '%d %i %h' '${path}' 2>/dev/null || echo absent`);
  const line = read.trim();
  if (line === "absent") return null;

  const [device, number, names] = line.split(/\s+/);
  return { device, number, names: Number(names) };
}

/**
 * The name this extension gives a link to a file: its volume and file number in hexadecimal.
 * Written out by hand, not read off the product.
 */
export function linkNameOf(identity, extension) {
  return `${BigInt(identity.device).toString(16)}-${BigInt(identity.number).toString(16)}${extension}`;
}

/** Null when there is none. */
export async function ignoreFileIn(container, treeRoot) {
  const read = await shell(
    container,
    `cat '${treeRoot}/${IGNORE_FILE}' 2>/dev/null || echo __absent__`,
  );
  const text = read.trim();
  return text === "__absent__" ? null : text;
}

/** Counted by identity, so a copy raises the count and a hard link does not. */
export async function distinctMediaUnder(container, root) {
  const counted = await shell(
    container,
    String.raw`find '${root}' -type f -name '*.mp4' -printf '%i\n' 2>/dev/null | sort -u | wc -l`,
  );
  return Number(counted.trim());
}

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

/** Leaves out hidden folders, which Cove's scan skips. */
export const libraryMediaUnder = async (container, root) =>
  (await mediaUnder(container, root)).filter((path) => !path.includes("/."));

/**
 * The tree's name for the library file under `root` whose path carries `marker`. The instance's
 * file row carries the same name.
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
