// Whisparr Sync's wiring on top of the shared harness at tests/e2e/: pre-fills the `extension`
// fixture option with this extension's own build paths, and re-exports the shared helpers.
//
// This file must stay at e2e/lib/: resolveExtensionPaths walks a fixed number of parents from the
// caller's own module URL.
import { randomUUID } from "node:crypto";

import { isolatedHarnessFixture, test as baseTest } from "@cove-extensions/e2e";
import { resolveExtensionPaths } from "@cove-extensions/e2e/resolve-extension";

import {
  extensionRoute,
  STASHDB_ENDPOINT,
  WORKER_PERIOD_SECONDS,
  WORKER_PERIOD_VARIABLE,
} from "./contract.mjs";

/** @import { ApiClient } from "@cove-extensions/e2e" */

export const WHISPARR_SYNC_EXTENSION = resolveExtensionPaths(import.meta.url, {
  srcProject: "WhisparrSync",
});

/**
 * An isolated Cove with this extension installed and its worker waking often. A spec taking the
 * shared `isolatedHarnessFixture` instead waits out the shipped period for each thing the worker does.
 */
export function isolatedCoveFixture() {
  return isolatedHarnessFixture(WHISPARR_SYNC_EXTENSION, {
    [WORKER_PERIOD_VARIABLE]: String(WORKER_PERIOD_SECONDS),
  });
}

export const test = baseTest.extend({
  extension: [WHISPARR_SYNC_EXTENSION, { scope: "worker", option: true }],
});

export { expect } from "@cove-extensions/e2e";

/**
 * Points this extension at one started Whisparr instance, by its in-network address: the request
 * leaves Cove's own process, which has no route to the host-published port.
 */
export async function connectWhisparr(api, whisparr) {
  const saved = await api.put(extensionRoute("settings"), {
    connection: {
      address: whisparr.internalBaseUrl,
      keyWrite: "replace",
      apiKey: whisparr.apiKey,
    },
  });
  if (saved.status !== 200) {
    throw new Error(
      `connectWhisparr: PUT ${extensionRoute("settings")} answered ${saved.status}: ${saved.text?.slice(0, 300)}`,
    );
  }
  return saved.json;
}

/**
 * Creates one Cove studio, optionally carrying the identity rows the connected instance reads or
 * inside a parent studio.
 *
 * @param {any} api
 * @param {{name: string, remoteIds?: object[], parentId?: number}} studio
 */
export async function seedCoveStudio(api, { name, remoteIds = [], parentId }) {
  return created(
    await api.post("/api/studios", { name, remoteIds, parentId }),
    "POST /api/studios",
  );
}

/**
 * Creates one Cove studio carrying `remoteId`, and puts that studio and `sceneCount` scenes under it
 * on the connected instance. The Missing tab draws the same blank region for a studio the instance
 * does not hold and for one it holds with no scenes.
 *
 * @returns {Promise<{studio: object, catalogue: {foreignId: string, title: string}[]}>}
 */
export async function seedHeldStudio(api, whisparr, { name, remoteId, sceneCount }) {
  const studio = await seedCoveStudio(api, {
    name,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
  });
  await whisparr.seedEntity({ kind: "studio", foreignId: remoteId, title: studio.name });

  const catalogue = Array.from({ length: sceneCount }, (_, index) => ({
    foreignId: `${remoteId}-${String(index)}`,
    title: `Catalogue Scene ${String(index)} ${studio.name}`,
  }));
  await whisparr.seedScenes({
    scenes: catalogue,
    studioForeignId: remoteId,
    studioTitle: studio.name,
  });
  return { studio, catalogue };
}

export async function seedCovePerformer(api, { name, remoteIds = [] }) {
  return created(await api.post("/api/performers", { name, remoteIds }), "POST /api/performers");
}

/**
 * Creates one Cove video, optionally carrying the identity rows the connected instance reads. It
 * holds no file: a card is drawn for a video without one.
 *
 * @param {ApiClient} api
 * @param {{title: string, remoteIds?: {endpoint: string, remoteId: string}[], studioId?: number}} video
 */
export async function seedCoveVideo(api, { title, remoteIds = [], studioId }) {
  return created(
    await api.post("/api/videos", {
      title,
      remoteIds,
      ...(studioId === undefined ? {} : { studioId }),
    }),
    "POST /api/videos",
  );
}

/**
 * Creates one Cove video with a StashDB identifier of its own, and answers with its id, its title and
 * that identifier. The title is `label` with the start of the identifier.
 *
 * Given `whisparr`, that instance holds the scene too, with `entry` on its row. The row is written into
 * the instance's own datastore, because an add through its API resolves the identifier against the
 * vendor's metadata service.
 */
export async function seedScene(api, label, { whisparr, ...entry } = {}) {
  const remoteId = randomUUID();
  const title = `${label} ${remoteId.slice(0, 8)}`;
  if (whisparr !== undefined) {
    await whisparr.seedEntity({ kind: "scene", foreignId: remoteId, title, ...entry });
  }
  const { id } = await seedCoveVideo(api, {
    title,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
  });
  return { id, title, remoteId };
}

/** The file paths of one video as Cove answers it, in one order. */
export const pathsOf = (video) => video.files.map((file) => file.path).toSorted();

function created(response, what) {
  if (response.status >= 300) {
    throw new Error(`${what} answered ${response.status}: ${response.text?.slice(0, 300)}`);
  }
  if (typeof response.json?.id !== "number") {
    throw new Error(
      `${what} answered ${response.status} with no id, so nothing below could address the entity it made: ${response.text?.slice(0, 300)}`,
    );
  }
  return response.json;
}
