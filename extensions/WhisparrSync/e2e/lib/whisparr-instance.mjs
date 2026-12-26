// What a spec reads from a running Whisparr and changes on it, through Whisparr's own API.
import { attemptUntil, pollUntil } from "@cove-extensions/e2e/poll";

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

const HARD_LINK_SETTING = "copyUsingHardlinks";

/**
 * Turns the instance's hard-link setting on or off, and its reading of media info off. Sample
 * detection holds an import whose media info states a runtime near zero, as every fixture file's does.
 */
export async function setHardLinks(instance, on) {
  const reported = await changeMediaManagement(instance, {
    [HARD_LINK_SETTING]: on,
    enableMediaInfo: false,
  });
  if (reported[HARD_LINK_SETTING] !== on) {
    throw new Error(
      `setHardLinks: the instance reports ${HARD_LINK_SETTING}=${JSON.stringify(reported[HARD_LINK_SETTING])} after being asked for ${String(on)}, so the run below is not the one the spec names`,
    );
  }
}

const RENAME_FOLDERS_SETTING = "autoRenameFolders";

/** Turns the instance's automatic folder rename on or off. */
export async function setRenameFolders(instance, on) {
  const reported = await changeMediaManagement(instance, { [RENAME_FOLDERS_SETTING]: on });
  if (reported[RENAME_FOLDERS_SETTING] !== on) {
    throw new Error(
      `setRenameFolders: the instance reports ${RENAME_FOLDERS_SETTING}=${JSON.stringify(reported[RENAME_FOLDERS_SETTING])} after being asked for ${String(on)}, so the check below is not about what this spec set`,
    );
  }
}

const NAMING_PATH = "/api/v5/config/naming";

/** Every naming setting the instance holds, as it reports them. */
export const namingSettings = (instance) =>
  instanceRead(
    instance,
    NAMING_PATH,
    "naming settings",
    (json) => typeof json?.standardSceneFormat === "string",
  );

/**
 * Changes the named naming settings and answers with everything the instance then reports.
 *
 * The whole resource is read and written back, because these config routes replace what they are
 * sent.
 */
export async function changeNaming(instance, change) {
  const wanted = { ...(await namingSettings(instance)), ...change };
  const written = await instance.put(NAMING_PATH, wanted);

  const reported = await namingSettings(instance);
  const refused = Object.keys(change).filter((member) => reported[member] !== change[member]);
  if (refused.length > 0) {
    throw new Error(
      `changeNaming: PUT ${NAMING_PATH} answered ${String(written.status)} and left ${refused.join(", ")} as it was: ${String(written.text).slice(0, 300)}`,
    );
  }
  return reported;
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

const FILE_ROWS_BUDGET_MS = 120_000;

/**
 * The instance's own file rows for the seeded entry, polled until it holds one: its queue runs
 * behind a finished run. Answers with whether a row arrived, the rows, and the last read.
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
