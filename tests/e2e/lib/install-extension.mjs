// Installs an extension through Cove's own ZIP upload, which loads it into the running host.
import { mkdtempSync, readdirSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { crc32 } from "node:zlib";
import { stageExtension } from "./stage-extension.mjs";

export async function installFromZip({
  baseUrl,
  token,
  repoRoot,
  publishDir,
  manifestPath,
  timeoutMs,
}) {
  const stagingRoot = mkdtempSync(join(tmpdir(), "cove-e2e-stage-"));
  try {
    const { id, path } = stageExtension({ repoRoot, publishDir, manifestPath, stagingRoot });

    const form = new FormData();
    form.set("file", new Blob([zipOf(path)]), `${id}.zip`);
    form.set("trustUnverified", "true");
    const response = await fetch(`${baseUrl}/api/extensions/install-from-zip`, {
      method: "POST",
      headers: { Authorization: `Bearer ${token}` },
      body: form,
      signal: AbortSignal.timeout(timeoutMs),
    });
    if (!response.ok) {
      throw new Error(
        `installFromZip: uploading ${id} answered ${response.status}: ${await response.text()}`,
      );
    }
    return { id };
  } finally {
    rmSync(stagingRoot, { recursive: true, force: true });
  }
}

/** The files directly in `dir` as an uncompressed ZIP, which Node has no writer for. */
function zipOf(dir) {
  const files = [];
  const directory = [];
  let offset = 0;
  for (const name of readdirSync(dir)) {
    const data = readFileSync(join(dir, name));
    const encodedName = Buffer.from(name);

    // The fields that a file's own header and its directory entry share. The rest stay zero.
    const fields = Buffer.alloc(26);
    fields.writeUInt16LE(20, 0); // version needed to extract
    fields.writeUInt16LE(0x21, 8); // the first date the format can hold
    fields.writeUInt32LE(crc32(data), 10);
    fields.writeUInt32LE(data.length, 14); // stored size
    fields.writeUInt32LE(data.length, 18); // original size
    fields.writeUInt16LE(encodedName.length, 22);

    const fileOffset = Buffer.alloc(4);
    fileOffset.writeUInt32LE(offset);
    const file = Buffer.concat([Buffer.from("PK\x03\x04"), fields, encodedName, data]);
    files.push(file);
    offset += file.length;
    directory.push(
      Buffer.from("PK\x01\x02\x14\x00"),
      fields,
      Buffer.alloc(10), // comment length, disk number and attributes
      fileOffset,
      encodedName,
    );
  }

  const entries = Buffer.concat(directory);
  const end = Buffer.alloc(22);
  end.write("PK\x05\x06");
  end.writeUInt16LE(files.length, 8); // entries on this disk
  end.writeUInt16LE(files.length, 10); // entries in total
  end.writeUInt32LE(entries.length, 12);
  end.writeUInt32LE(offset, 16);
  return Buffer.concat([...files, entries, end]);
}
