// Whisparr Sync's wiring on top of the shared harness at tests/e2e/: pre-fills the `extension`
// fixture option with this extension's own build paths, and re-exports the shared helpers.
//
// This file must stay at e2e/lib/: resolveExtensionPaths walks a fixed number of parents from the
// caller's own module URL.
import { isolatedHarnessFixture, test as baseTest } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { resolveExtensionPaths } from "@cove-extensions/e2e/resolve-extension";

import {
  BACKSTOP_FLOOR_VARIABLE,
  BACKSTOP_INTERVAL_FLOOR_SECONDS,
  extensionRoute,
  STASHDB_ENDPOINT,
} from "./contract.mjs";

/** @import { ApiClient } from "@cove-extensions/e2e" */

export const WHISPARR_SYNC_EXTENSION = resolveExtensionPaths(import.meta.url, {
  srcProject: "WhisparrSync",
});

/**
 * An isolated Cove with this extension installed and its backstop floor shortened. A spec taking the
 * shared `isolatedHarnessFixture` instead waits out the shipped interval on every backstop pass.
 */
export function isolatedCoveFixture() {
  return isolatedHarnessFixture(WHISPARR_SYNC_EXTENSION, {
    [BACKSTOP_FLOOR_VARIABLE]: String(BACKSTOP_INTERVAL_FLOOR_SECONDS),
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

/** Creates one Cove studio, optionally carrying the identity rows the connected instance reads. */
export async function seedCoveStudio(api, { name, remoteIds = [] }) {
  return created(await api.post("/api/studios", { name, remoteIds }), "POST /api/studios");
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

  const catalogue = Array.from({ length: sceneCount }, (_, index) => {
    const letter = String.fromCodePoint(65 + index);
    return {
      foreignId: `${remoteId}-${letter.toLowerCase()}`,
      title: `Catalogue Scene ${letter} ${studio.name}`,
    };
  });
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

const COMMAND_ROUTE = "/api/v5/command";

// A pattern rather than the command names, so a spec asserting on it names no verb that downloads.
const SEARCH_COMMAND = /search/i;

/** Every command the instance has been asked to run whose name says it searches. */
export const searching = (roster) => roster.filter((name) => SEARCH_COMMAND.test(name));

/**
 * One read off the instance, which throws on a refusal. A refusal answered with an empty value would
 * read as an instance holding nothing.
 */
export async function instanceRead(api, route, expected, holds) {
  const answered = await api.get(route);
  if (answered.status !== 200 || !holds(answered.json)) {
    throw new Error(
      `whisparr instance: ${route} answered ${String(answered.status)} with no ${expected}: ${String(answered.text).slice(0, 300)}`,
    );
  }
  return answered.json;
}

/**
 * The command roster and the queue total, which is the observable form of a started search. The
 * roster is never expected to be empty, because the instance runs scheduled tasks of its own.
 */
export async function whisparrActivity(api) {
  const commands = await instanceRead(api, COMMAND_ROUTE, "roster", Array.isArray);
  const queue = await instanceRead(api, "/api/v5/queue", "queue", (json) =>
    Number.isInteger(json?.totalRecords),
  );
  return {
    commandNames: commands.map((command) => command.name),
    queueTotal: queue.totalRecords,
  };
}

/** The ids of the commands of one name the instance has been sent. */
export const commandsNamed = async (api, name) =>
  (await instanceRead(api, COMMAND_ROUTE, "roster", Array.isArray))
    .filter((command) => command.name === name)
    .map((command) => command.id);

/**
 * Makes the instance read one entry's folder again. Its refresh would ask the metadata service first,
 * which knows no invented scene.
 */
export async function rescan(api, entryId) {
  const sent = await api.post(COMMAND_ROUTE, { name: "RescanMovie", movieId: entryId });
  await pollUntil(
    async () => (await api.get(`${COMMAND_ROUTE}/${String(sent.json?.id)}`)).json?.status,
    (status) => status === "completed",
    { timeoutMs: 60_000, label: "Whisparr's rescan to complete" },
  );
}

/**
 * What the instance could acquire with. A fixture that grew an indexer would make a never-searched
 * claim mean something else.
 */
export async function whisparrAcquisitionSurface(api) {
  const indexers = await instanceRead(api, "/api/v5/indexer", "list", Array.isArray);
  const clients = await instanceRead(api, "/api/v5/downloadclient", "list", Array.isArray);
  return { indexers: indexers.length, downloadClients: clients.length };
}

const MEDIA_MANAGEMENT_ROUTE = "/api/v5/config/mediamanagement";
const isSettings = (json) => typeof json === "object" && json !== null && !Array.isArray(json);

/** Every media management setting the instance holds, as it reports them. */
export const mediaManagement = (api) =>
  instanceRead(api, MEDIA_MANAGEMENT_ROUTE, "settings", isSettings);

/**
 * Rewrites the instance's media-management settings with `change` applied, and answers with what
 * the instance then reports.
 *
 * The whole resource is read and written back, because these config routes replace what they are
 * sent: a body carrying only the change would blank the rest.
 */
export async function changeMediaManagement(api, change) {
  const current = await mediaManagement(api);
  const written = await api.put(MEDIA_MANAGEMENT_ROUTE, { ...current, ...change });
  if (written.status >= 300) {
    throw new Error(
      `whisparr instance: PUT ${MEDIA_MANAGEMENT_ROUTE} answered ${String(written.status)}: ${String(written.text).slice(0, 300)}`,
    );
  }
  return await mediaManagement(api);
}

/** One entity as the instance holds it right now, or null where it holds none. */
export async function whisparrEntity(api, kind, foreignId) {
  const read = await api.get(`/api/v5/${kind}/${encodeURIComponent(foreignId)}`);
  return read.status === 200 ? read.json : null;
}

const isList = Array.isArray;
const isHistoryPage = (json) =>
  Array.isArray(json?.records) && Number.isInteger(json?.totalRecords);
const historyRoute = (pageSize) =>
  `/api/v5/history?page=1&pageSize=${String(pageSize)}&sortKey=date&sortDirection=descending`;

// What the instance renders an import as. Transcribed, because the extension's walk selects on this
// string.
const IMPORTED_EVENT_TYPE = "downloadFolderImported";

/** The instance's own file rows for the catalogue entry an owned file lands on. */
export const ownedFileRows = (api, entryId) =>
  instanceRead(api, `/api/v5/moviefile?movieId=${String(entryId)}`, "list", isList);

/** Where the instance itself says it keeps the entry, read off its own row. */
export async function entryPath(api, entryId) {
  const entry = await instanceRead(
    api,
    `/api/v5/movie/${String(entryId)}`,
    "catalogue entry naming a path",
    (json) => typeof json?.path === "string",
  );
  return entry.path;
}

/**
 * Whether the catalogue entry itself reads as holding a file. A file can be registered and attached
 * to nothing, which leaves the entry reading as one the instance holds no file for.
 */
export async function ownedEntryHoldsFile(api, entryId) {
  const entry = await instanceRead(
    api,
    `/api/v5/movie/${String(entryId)}`,
    "catalogue entry reporting a size",
    (json) => Number.isInteger(json?.sizeOnDisk),
  );
  return entry.sizeOnDisk > 0;
}

/** The one scene identifier the instance itself declares, read off a route this extension never calls. */
export async function declaredSceneIdentifier(api) {
  const movies = await instanceRead(api, "/api/v5/movie", "list", isList);
  const declared = movies.map((movie) => movie.stashId).filter(Boolean);
  if (declared.length !== 1) {
    throw new Error(
      `whisparr instance: /api/v5/movie declares ${String(declared.length)} scene identifier(s), so there is nothing single for a channel to agree on: ${JSON.stringify(declared)}`,
    );
  }
  return String(declared[0]);
}

/** The history records the instance answers with, newest first. */
export async function historyRows(api) {
  return (await instanceRead(api, historyRoute(50), "history page", isHistoryPage)).records;
}

/** What the instance itself holds: how many notifications, and how many history records. */
export async function instanceState(api) {
  const notifications = await instanceRead(api, "/api/v5/notification", "list", isList);
  const page = await instanceRead(api, historyRoute(1), "history page", isHistoryPage);
  return { notifications: notifications.length, historyRecords: page.totalRecords };
}

/**
 * The stored event type integer the instance renders an import under, read off what its seeded
 * history rendered. A row seeded under another number is one the walk correctly ignores.
 */
export function historyEventTypeId(whisparr) {
  const rendered = whisparr.history?.eventTypeNames ?? {};
  const found = Object.entries(rendered).find(([, name]) => name === IMPORTED_EVENT_TYPE);
  const id = Number(found?.[0]);
  if (!Number.isInteger(id)) {
    throw new Error(
      `whisparr instance: no seeded row rendered as ${IMPORTED_EVENT_TYPE}; the instance rendered ${JSON.stringify(rendered)}`,
    );
  }
  return id;
}
