// What a spec reads from a running Whisparr and changes on it, through Whisparr's own API.
import { attemptUntil, pollUntil } from "@cove-extensions/e2e/poll";

const COMMAND_ROUTE = "/api/v5/command";

// A pattern, so that a spec names no command that downloads.
const SEARCH_COMMAND = /search/i;

export const searching = (roster) => roster.filter((name) => SEARCH_COMMAND.test(name));

/** Throws on a refusal, because an empty value would read as an instance that holds nothing. */
export async function instanceRead(api, route, expected, holds) {
  return bodyOf(await api.get(route), route, expected, holds);
}

function bodyOf(answered, route, expected, holds) {
  if (answered.status !== 200 || !holds(answered.json)) {
    throw new Error(
      `whisparr instance: ${route} answered ${String(answered.status)} with no ${expected}: ${String(answered.text).slice(0, 300)}`,
    );
  }
  return answered.json;
}

/** The roster is never empty, because the instance runs scheduled tasks of its own. */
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

const UNFINISHED = new Set(["queued", "started"]);
const IDLE_BUDGET_MS = 60_000;

/**
 * The name of every command, once none is queued or running. A finished command cannot start
 * another, so a name that is absent then was never asked for.
 */
export async function commandNamesWhenIdle(api) {
  const commands = await pollUntil(
    () => instanceRead(api, COMMAND_ROUTE, "roster", Array.isArray),
    (listed) => !listed.some((command) => UNFINISHED.has(command.status)),
    { timeoutMs: IDLE_BUDGET_MS, intervalMs: 500, label: "Whisparr to finish its commands" },
  );
  return commands.map((command) => command.name);
}

export const commandsNamed = async (api, name) =>
  (await instanceRead(api, COMMAND_ROUTE, "roster", Array.isArray))
    .filter((command) => command.name === name)
    .map((command) => command.id);

/**
 * Makes the instance read one entry's folder again. A refresh would also replace the seeded scene's
 * details with the metadata stub's.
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
 * What the instance could download with. A spec checks it, because an instance with an indexer
 * changes what "never searched" proves.
 */
export async function whisparrAcquisitionSurface(api) {
  const indexers = await instanceRead(api, "/api/v5/indexer", "list", Array.isArray);
  const clients = await instanceRead(api, "/api/v5/downloadclient", "list", Array.isArray);
  return { indexers: indexers.length, downloadClients: clients.length };
}

/**
 * Answers with every setting the instance then reports. The whole resource is written back, because
 * the route blanks what a body leaves out.
 */
async function changeSettings(instance, route, read, change) {
  const written = await instance.put(route, { ...(await read(instance)), ...change });
  const reported = await read(instance);
  const refused = Object.keys(change).filter((member) => reported[member] !== change[member]);
  if (written.status >= 300 || refused.length > 0) {
    throw new Error(
      `whisparr instance: PUT ${route} answered ${String(written.status)} and left [${refused.join(", ")}] as it was: ${String(written.text).slice(0, 300)}`,
    );
  }
  return reported;
}

const MEDIA_MANAGEMENT_ROUTE = "/api/v5/config/mediamanagement";
const isObject = (json) => typeof json === "object" && json !== null && !Array.isArray(json);

export const mediaManagement = (api) =>
  instanceRead(api, MEDIA_MANAGEMENT_ROUTE, "settings", isObject);

export const changeMediaManagement = (instance, change) =>
  changeSettings(instance, MEDIA_MANAGEMENT_ROUTE, mediaManagement, change);

const NAMING_ROUTE = "/api/v5/config/naming";

export const namingSettings = (instance) =>
  instanceRead(
    instance,
    NAMING_ROUTE,
    "naming settings",
    (json) => typeof json?.standardSceneFormat === "string",
  );

export const changeNaming = (instance, change) =>
  changeSettings(instance, NAMING_ROUTE, namingSettings, change);

const HOST_ROUTE = "/api/v5/config/host";

export const hostSettings = (instance) => instanceRead(instance, HOST_ROUTE, "settings", isObject);

export const changeHostSettings = (instance, change) =>
  changeSettings(instance, HOST_ROUTE, hostSettings, change);

const INDEXER_SETTINGS_ROUTE = "/api/v5/config/indexer";

export const indexerSettings = (instance) =>
  instanceRead(instance, INDEXER_SETTINGS_ROUTE, "settings", isObject);

export const changeIndexerSettings = (instance, change) =>
  changeSettings(instance, INDEXER_SETTINGS_ROUTE, indexerSettings, change);

/** Null when the instance holds none. */
export async function whisparrEntity(api, kind, foreignId) {
  const route = `/api/v5/${kind}/${encodeURIComponent(foreignId)}`;
  const answered = await api.get(route);
  return answered.status === 404 ? null : bodyOf(answered, route, kind, isObject);
}

const isList = Array.isArray;

/** Undefined when the instance holds none. */
export const sceneResource = async (api, foreignId) =>
  (
    await instanceRead(
      api,
      `/api/v5/movie?stashId=${encodeURIComponent(foreignId)}`,
      "list",
      isList,
    )
  )[0];

/** Each names its scene in `foreignId`. */
export const exclusionsOf = (api) => instanceRead(api, "/api/v5/exclusions", "list", isList);

const isHistoryPage = (json) =>
  Array.isArray(json?.records) && Number.isInteger(json?.totalRecords);
const historyRoute = (pageSize) =>
  `/api/v5/history?page=1&pageSize=${String(pageSize)}&sortKey=date&sortDirection=descending`;

// The instance's name for an import, which the extension's history read selects on. Written out by
// hand.
const IMPORTED_EVENT_TYPE = "downloadFolderImported";

export const ownedFileRows = (api, entryId) =>
  instanceRead(api, `/api/v5/moviefile?movieId=${String(entryId)}`, "list", isList);

const FILE_ROWS_BUDGET_MS = 120_000;

/**
 * Polls for a file row of the entry, because the instance's queue runs behind a finished run.
 * Answers as `attemptUntil` does.
 */
export async function fileRowsAfter(instance, entryId) {
  return await attemptUntil(
    async (_signal, record) => {
      const rows = await ownedFileRows(instance, entryId);
      record(`${String(rows.length)} file row(s)`);
      return rows.length > 0 ? { value: rows } : null;
    },
    {
      timeoutMs: FILE_ROWS_BUDGET_MS,
      intervalMs: 1_000,
      label: "the instance's own file rows for the seeded entry",
    },
  );
}

export async function entryPath(api, entryId) {
  const entry = await instanceRead(
    api,
    `/api/v5/movie/${String(entryId)}`,
    "catalogue entry naming a path",
    (json) => typeof json?.path === "string",
  );
  return entry.path;
}

/** A file can be registered and attached to no entry, so the entry's own size is read. */
export async function ownedEntryHoldsFile(api, entryId) {
  const entry = await instanceRead(
    api,
    `/api/v5/movie/${String(entryId)}`,
    "catalogue entry reporting a size",
    (json) => Number.isInteger(json?.sizeOnDisk),
  );
  return entry.sizeOnDisk > 0;
}

/** The quality profile `id` names, and another one that the instance offers. */
export async function profilesBeside(api, id) {
  const offered = await instanceRead(api, "/api/v5/qualityprofile", "list", isList);
  return {
    current: offered.find((profile) => profile.id === id),
    other: offered.find((profile) => profile.id !== id),
  };
}

/** Throws unless the instance holds exactly one scene. */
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

/** Newest first. */
export async function historyRows(api) {
  return (await instanceRead(api, historyRoute(50), "history page", isHistoryPage)).records;
}

export async function instanceState(api) {
  const notifications = await instanceRead(api, "/api/v5/notification", "list", isList);
  const page = await instanceRead(api, historyRoute(1), "history page", isHistoryPage);
  return { notifications: notifications.length, historyRecords: page.totalRecords };
}

/**
 * The stored event type number that the instance renders as an import, taken from its seeded
 * history.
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
