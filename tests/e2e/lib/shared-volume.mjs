// A Docker volume two or more containers in one test mount, so a file one of them writes is the same
// file another reads. Whisparr imports a completed download by hardlink, which cannot cross a device,
// so a copy in each container would not do.
import {
  getContainerRuntimeClient,
  getReaper,
  LABEL_TESTCONTAINERS_SESSION_ID,
} from "testcontainers";
import { randomUUID } from "node:crypto";

/**
 * Creates a volume for this harness alone and returns its name with a `remove()` beside it.
 *
 * @returns {Promise<{ name: string, remove: () => Promise<void> }>}
 */
export async function createSharedVolume() {
  const client = await getContainerRuntimeClient();
  const { sessionId } = await getReaper(client);
  const name = `cove-e2e-shared-${randomUUID()}`;

  await client.container.dockerode.createVolume({
    Name: name,
    // Testcontainers labels only what it creates itself. With its session on the volume, its reaper
    // removes the volume of a run that was killed before `remove()`.
    Labels: { [LABEL_TESTCONTAINERS_SESSION_ID]: sessionId },
  });

  return {
    name,

    // Never throws: teardown calls it in a `finally`, where an error would replace the failure that
    // got it there. The reaper takes a volume that a container still held.
    async remove() {
      await client.container.dockerode
        .getVolume(name)
        .remove({ force: true })
        .catch(() => {});
    },
  };
}
