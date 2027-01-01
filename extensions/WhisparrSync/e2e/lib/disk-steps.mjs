// Reads and changes the files of a library through a shell. Files are compared by identity, because a hard
// link and a copy look alike in a listing.
import { expect } from "@cove-extensions/e2e";
import { fileOf } from "@cove-extensions/e2e/cove-api";

import { COVE_SHARED, OTHER_DRIVE } from "./contract.mjs";

/** Throws on a non-zero exit. */
async function shell(container, line) {
  const ran = await container.exec(["sh", "-c", line], { user: "root" });
  if (ran.exitCode !== 0) {
    throw new Error(`disk-steps: \`${line}\` exited ${String(ran.exitCode)}: ${ran.output.trim()}`);
  }
  return ran.output;
}

/** Lets both products write a library root they share, and its files. */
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
      `disk-steps: ${COVE_SHARED} and ${OTHER_DRIVE} are one filesystem, device ${device}`,
    );
  }
}

export async function renameOnDisk(container, path, to) {
  await shell(container, `mv '${path}' '${to}'`);
}

/**
 * Makes a video big enough for Cove to know it again under another name. The added part is an empty box.
 * The file gets an older time, because a scan leaves out a file that changed just before. `filledWith` is
 * one character, which makes files of the same video different for Whisparr.
 */
export async function growOnDisk(container, path, filledWith = "\\0") {
  await shell(
    container,
    `{ printf '\\000\\001\\206\\240free'; head -c 99992 /dev/zero | tr '\\0' '${filledWith}'; } >> '${path}' && touch -d '1 hour ago' '${path}'`,
  );
}

export async function removeOnDisk(container, path) {
  await shell(container, `rm -f '${path}'`);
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

/** Has Cove move the files of videos to a folder, which it makes first. */
export async function moveInCove(api, container, videos, folder) {
  await shell(container, `mkdir -p '${folder}' && chown cove:cove '${folder}'`);
  const files = await Promise.all(videos.map((video) => fileOf(api, video.id)));
  const moving = await api.post("/api/files/move", {
    fileIds: files.map((file) => file.id),
    destinationPath: `${folder}/`,
  });
  // Cove answers success for a file it did not move.
  expect(moving.json?.moved, moving.text).toBe(videos.length);
}
