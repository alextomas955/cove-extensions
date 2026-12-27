// A stand-in for a service outside the test, as one Node script in a container on Cove's network.
import { GenericContainer, Wait } from "testcontainers";

export const STUB_IMAGE = "node:22-alpine";

const SERVER_IN_CONTAINER = "/stub/server.mjs";

/**
 * Runs the script at `server` as `node server.mjs <port> <...args>`, answering to `aliases` on
 * `network`, and returns the started container. The script must print a line that says "serving" once
 * it listens.
 *
 * @param {{network: string, aliases: string[], server: string, port: number, args?: string[],
 *          files?: {source: string, target: string}[]}} options `files` are copied in beside the script
 */
export async function startNodeStub({ network, aliases, server, port, args = [], files = [] }) {
  return await new GenericContainer(STUB_IMAGE)
    .withNetworkMode(network)
    .withNetworkAliases(...aliases)
    .withExposedPorts(port)
    .withCopyFilesToContainer([{ source: server, target: SERVER_IN_CONTAINER }, ...files])
    .withCommand(["node", SERVER_IN_CONTAINER, String(port), ...args])
    .withWaitStrategy(Wait.forLogMessage(/serving/))
    .withStartupTimeout(60_000)
    .start();
}
