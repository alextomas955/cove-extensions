// Whisparr Sync's wiring on top of the shared harness at tests/e2e/: pre-fills the `extension`
// fixture option with this extension's own build paths, and re-exports the shared helpers.
//
// The harness is imported by package name through npm workspaces. A second @playwright/test install
// under this directory would break Playwright's module singleton, so this must never declare one.
//
// This file must stay at e2e/lib/: resolveExtensionPaths walks a fixed number of parents from the
// caller's own module URL, so moving it silently relocates every path it derives.
import { isolatedHarnessFixture, test as baseTest } from "@cove-extensions/e2e";
import { resolveExtensionPaths } from "@cove-extensions/e2e/resolve-extension";
import { whisparrFixtures } from "@cove-extensions/e2e/whisparr";

export const WHISPARR_SYNC_EXTENSION = resolveExtensionPaths(import.meta.url, {
  srcProject: "WhisparrSync",
});

/**
 * An isolated Cove with this extension installed, and its backstop floor shortened.
 *
 * Every spec that needs its own instance takes this rather than the shared
 * `isolatedHarnessFixture`, so the floor the container clamps to is decided once. A spec reaching
 * past it gets the shipped thirty seconds and waits a wake period on every backstop pass.
 */
export function isolatedCoveFixture() {
  return isolatedHarnessFixture(WHISPARR_SYNC_EXTENSION, {
    [BACKSTOP_FLOOR_VARIABLE]: String(BACKSTOP_INTERVAL_FLOOR_SECONDS),
  });
}

// The Whisparr fixtures are taken here rather than offered by the shared harness. Nothing outside
// this extension starts a Whisparr, and a fixture on the shared `test` would be loaded by every
// extension's specs whether or not they have one.
export const test = baseTest.extend({
  extension: [WHISPARR_SYNC_EXTENSION, { scope: "worker", option: true }],
  ...whisparrFixtures(),
});

export { expect } from "@cove-extensions/e2e";

import {
  BACKSTOP_FLOOR_VARIABLE,
  BACKSTOP_INTERVAL_FLOOR_SECONDS,
  extensionRoute,
  STASHDB_ENDPOINT,
} from "./contract.mjs";

/**
 * Points this extension at one started Whisparr instance.
 *
 * The address is the instance's IN-NETWORK one: the request under test leaves Cove's own process,
 * and a Cove container has no route to the host-published port a test process uses.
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
 * Creates one Cove studio, optionally carrying the identity rows the connected instance reads.
 *
 * A studio created with no `remoteIds` is the ordinary case rather than a rare one: a real library
 * holds studios that carry no id from the instance's scene source.
 */
export async function seedCoveStudio(api, { name, remoteIds = [] }) {
  return created(await api.post("/api/studios", { name, remoteIds }), "POST /api/studios");
}

/**
 * Creates one Cove studio carrying `remoteId`, and puts that studio and `sceneCount` scenes under it
 * on the connected instance.
 *
 * The instance is what lists a studio's scenes, so a studio it does not hold lists none, and one it
 * holds with no works answers an empty catalogue. The tab draws the same blank region for both.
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
  for (const scene of catalogue) {
    await whisparr.seedEntity({
      kind: "scene",
      foreignId: scene.foreignId,
      title: scene.title,
      studioForeignId: remoteId,
      studioTitle: studio.name,
    });
  }
  return { studio, catalogue };
}

/** @see seedCoveStudio */
export async function seedCovePerformer(api, { name, remoteIds = [] }) {
  return created(await api.post("/api/performers", { name, remoteIds }), "POST /api/performers");
}

/**
 * Creates one Cove video, optionally carrying the identity rows the connected instance reads.
 *
 * No file: a video carries its identity rows whether or not the library holds a file for it, and the
 * card a status is drawn on is the one the grid draws from the video.
 *
 * @see seedCoveStudio
 */
export async function seedCoveVideo(api, { title, remoteIds = [], studioId }) {
  return created(
    await api.post("/api/videos", {
      title,
      remoteIds,
      // Omitted rather than sent as null, so a caller naming no studio leaves the field to the host
      // rather than writing an absence over whatever it defaults to.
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

/**
 * What a started search looks like on the roster.
 *
 * A pattern rather than the command names, so a spec asserting on it names no verb that downloads.
 * Written here rather than in each spec that reads a roster: a spec that copied it would be free to
 * copy it slightly differently, and the two would then disagree about what a search is.
 */
const SEARCH_COMMAND = /search/i;

/** Every command the instance has been asked to run whose name says it searches. */
export const searching = (roster) => roster.filter((name) => SEARCH_COMMAND.test(name));

/**
 * One read off the instance, refused rather than answered with a substitute.
 *
 * The status as well as the shape. A refusal and an instance holding nothing are different facts,
 * and a substitute makes the first read as the second: every never-searched claim in this folder
 * rests on a roster, and a roster substituted for a refusal is empty of searching commands however
 * the gesture behaved.
 */
async function instanceRead(api, route, expected, holds) {
  const answered = await api.get(route);
  if (answered.status !== 200 || !holds(answered.json)) {
    throw new Error(
      `whisparr instance: ${route} answered ${String(answered.status)} with no ${expected}: ${String(answered.text).slice(0, 300)}`,
    );
  }
  return answered.json;
}

/**
 * The command roster and the queue total, which is the observable form of a started search.
 *
 * Both are read from the instance itself. The roster is never expected to be EMPTY: the instance
 * runs scheduled tasks of its own and they appear here. What a spec asserts on is the absence of a
 * command whose name says it searches.
 */
export async function whisparrActivity(api) {
  const commands = await instanceRead(api, "/api/v5/command", "roster", Array.isArray);
  const queue = await instanceRead(api, "/api/v5/queue", "queue", (json) =>
    Number.isInteger(json?.totalRecords),
  );
  return {
    commandNames: commands.map((command) => command.name),
    queueTotal: queue.totalRecords,
  };
}

/**
 * What the instance could acquire with, which is what bounds every never-searched claim taken
 * against it.
 *
 * Read rather than assumed: a fixture that grew an indexer would make these gestures acquisitive and
 * no assertion in either spec would notice.
 */
export async function whisparrAcquisitionSurface(api) {
  const indexers = await instanceRead(api, "/api/v5/indexer", "list", Array.isArray);
  const clients = await instanceRead(api, "/api/v5/downloadclient", "list", Array.isArray);
  return { indexers: indexers.length, downloadClients: clients.length };
}

const MEDIA_MANAGEMENT_ROUTE = "/api/v5/config/mediamanagement";
const isSettings = (json) => typeof json === "object" && json !== null && !Array.isArray(json);

/**
 * Rewrites the instance's media-management settings with `change` applied, and answers with what
 * the instance then reports.
 *
 * The whole resource is read and written back with only the named members changed: these config
 * routes REPLACE what they are sent, so a body carrying only the change would blank the rest.
 */
export async function changeMediaManagement(api, change) {
  const current = await instanceRead(api, MEDIA_MANAGEMENT_ROUTE, "settings", isSettings);
  const written = await api.put(MEDIA_MANAGEMENT_ROUTE, { ...current, ...change });
  if (written.status >= 300) {
    throw new Error(
      `whisparr instance: PUT ${MEDIA_MANAGEMENT_ROUTE} answered ${String(written.status)}: ${String(written.text).slice(0, 300)}`,
    );
  }
  return await instanceRead(api, MEDIA_MANAGEMENT_ROUTE, "settings", isSettings);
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

/**
 * What the instance renders an import as. Transcribed rather than read off the instance: the walk
 * selects on this string, so a reader deriving it would select on whatever the walk selects on.
 */
const IMPORTED_EVENT_TYPE = "downloadFolderImported";

/** The instance's own file rows for the catalogue entry an owned file lands on. */
export const ownedFileRows = (api, entryId) =>
  instanceRead(api, `/api/v5/moviefile?movieId=${String(entryId)}`, "list", isList);

/** Where the instance itself says it keeps the entry, read off its own row. */
export async function entryPath(api, entryId) {
  return (await api.get(`/api/v5/movie/${String(entryId)}`)).json?.path;
}

/**
 * Whether the catalogue entry itself reads as holding a file.
 *
 * A separate fact from the file rows: a file can be registered and attached to nothing, which leaves
 * the entry still reading as one the instance holds no file for. The size it reports on disk is a
 * read of the file rather than of the row that points at one.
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
export async function historyRows(api, { pageSize = 50 } = {}) {
  return (await instanceRead(api, historyRoute(pageSize), "history page", isHistoryPage)).records;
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
