// The state a Whisparr instance must hold before anything can be asked of it, written into its own
// database: import history, which no route creates, and catalogue entities, whose add route calls the
// vendor's metadata service.
//
// Each seeder is a committed file copied in. A script assembled in a shell heredoc carries CRLF into
// every path it handles. The copy creates /opt/harness root-owned, so no other user in the container
// can put a file where one of these is about to be run from.
import { join } from "node:path";
import { attemptUntil } from "./poll.mjs";
import { APP_USER } from "./whisparr-images.mjs";

const SEEDER_SOURCE = join(import.meta.dirname, "whisparr-seed-history.py");
const SEEDER_TARGET = "/opt/harness/whisparr-seed-history.py";

const ENTITY_SEEDER_SOURCE = join(import.meta.dirname, "whisparr-seed-entities.py");
const ENTITY_SEEDER_TARGET = "/opt/harness/whisparr-seed-entities.py";

// How each seeded kind is read back, addressed the way the extension itself addresses it. A scene's
// answer is a list of zero rows or one.
const ENTITY_READ_BACK = {
  studio: (foreignId) => `/api/v5/studio/${encodeURIComponent(foreignId)}`,
  performer: (foreignId) => `/api/v5/performer/${encodeURIComponent(foreignId)}`,
  scene: (foreignId) => `/api/v5/movie?stashId=${encodeURIComponent(foreignId)}`,
};

const QUALITY_PROFILE_PATH = "/api/v5/qualityprofile";

// Enough rows to span every event type the seeder writes.
const DEFAULT_HISTORY_ROWS = 3;

// A write made from outside the app is not read-your-writes through its API: the reader answers an
// empty page for a short while after the rows are committed and visible to SQL.
const READ_BACK_TIMEOUT_MS = 30_000;

/**
 * Writes `count` rows of import history into the instance's own database and reads them back through
 * its history API. Returns the written row count, the integer-to-name rendering of every event type
 * written, and the records themselves.
 *
 * The read-back is needed because the history reader inner-joins to the parent library row and drops
 * a history row whose parent is missing, with no error.
 *
 * `data` gives the rows a payload: one entry per row from the newest down, each an object of string
 * values written into that row's `Data` column, which is where a reported path lives. Without it
 * every row carries an empty object.
 *
 * `eventTypes` names the stored EventType integers to cycle over the rows, and defaults to the pair
 * the seeder declares. The rows descend a minute apart, so a caller that needs a row of one kind to
 * be the newest names that kind alone.
 *
 * `minutesAgo` dates the newest row that many minutes before now, for a row older than something
 * the test did first. Without it the newest row is dated now.
 *
 * `expectedTotal` is what the read-back waits for the instance to report, and defaults to `count`. A
 * second seed against an instance that already has a past must pass the running total.
 *
 * @param {{container: import("testcontainers").StartedTestContainer, api: {get: Function},
 *          count?: number, data?: (Record<string,string>|null)[], eventTypes?: number[],
 *          minutesAgo?: number, expectedTotal?: number}} options
 */
export async function seedHistory({
  container,
  api,
  count = DEFAULT_HISTORY_ROWS,
  data,
  eventTypes,
  minutesAgo,
  expectedTotal = count,
}) {
  await container.copyFilesToContainer([{ source: SEEDER_SOURCE, target: SEEDER_TARGET }]);
  await container.exec(["chown", APP_USER, SEEDER_TARGET], { user: "root" });
  const written = await runSeeder(container, count, data, eventTypes, minutesAgo);

  const {
    settled,
    value: readBack,
    note,
  } = await attemptUntil(
    async (_signal, record) => {
      const response = await api.get(`/api/v5/history?page=1&pageSize=${expectedTotal + 2}`);
      record(`${response.status} with totalRecords ${response.json?.totalRecords ?? "absent"}`);
      return response.status === 200 && response.json?.totalRecords === expectedTotal
        ? { value: response }
        : null;
    },
    { timeoutMs: READ_BACK_TIMEOUT_MS, intervalMs: 500, label: "seedHistory" },
  );
  if (!settled) {
    throw new Error(
      `seedHistory: the instance took ${count} row(s), and GET /api/v5/history still answered ${note} after ${READ_BACK_TIMEOUT_MS}ms while waiting for totalRecords ${expectedTotal}. ` +
        "The likeliest cause is an orphaned seed: the reader inner-joins each history row to its parent library row and silently drops any whose parent is missing, so the table keeps the rows while the API reports none of them.",
    );
  }

  return {
    count,
    totalRecords: expectedTotal,
    eventTypeNames: renderedEventTypes(written, readBack.json.records),
    readBack,
  };
}

/**
 * Writes one studio, performer or scene into the instance's own database, and answers with it as
 * the instance's API then projects it.
 *
 * A row the app will not project is indistinguishable from one that was never written, so the row is
 * read back and its absence throws.
 *
 * @param {{container: import("testcontainers").StartedTestContainer, api: {get: Function},
 *          kind: "studio"|"performer"|"scene", foreignId: string, title: string,
 *          rootFolderPath: string, qualityProfileId?: number, monitored?: boolean,
 *          studioForeignId?: string, studioTitle?: string, releaseDate?: string,
 *          visibility?: "hidden"|"visible"}} options
 * @returns {Promise<object>} the entity as the instance projects it, its row id included
 */
export async function seedEntity({ container, api, kind, foreignId, title, ...shared }) {
  if (!Object.hasOwn(ENTITY_READ_BACK, kind)) {
    throw new Error(
      `seedEntity: no resource is declared for kind "${kind}"; declared kinds are ${Object.keys(ENTITY_READ_BACK).join(", ")}.`,
    );
  }
  await runEntitySeeder(container, api, shared, [
    "--kind",
    kind,
    "--foreign-id",
    foreignId,
    "--title",
    title,
  ]);

  const address = ENTITY_READ_BACK[kind](foreignId);
  const projected = await api.get(address);
  const answered = Array.isArray(projected.json) ? projected.json[0] : projected.json;
  if (projected.status !== 200 || answered === undefined) {
    throw new Error(
      `seedEntity: the instance answered GET ${address} with ${projected.status} and ${answered === undefined ? "no row" : "a row"} after the seed. ` +
        "The row is in the table and the app will not project it, so nothing asserted against this entity would be about the extension.",
    );
  }
  return answered;
}

/**
 * Writes several scenes into the instance's database in a single run, without reading them back.
 * One {@link seedEntity} per scene pays a file copy and a process start for each, which is too slow
 * for a catalogue worth paging through.
 *
 * @param {{container: object, api: {get: Function},
 *          scenes: {foreignId: string, title: string,
 *                   performers?: {foreignId: string, name: string}[]}[],
 *          rootFolderPath: string,
 *          qualityProfileId?: number, monitored?: boolean, studioForeignId?: string,
 *          studioTitle?: string, releaseDate?: string}} options
 */
export async function seedScenes({ container, api, scenes, ...shared }) {
  await runEntitySeeder(container, api, shared, [
    "--kind",
    "scene",
    "--scenes",
    JSON.stringify(scenes),
  ]);
}

async function runEntitySeeder(
  container,
  api,
  {
    rootFolderPath,
    qualityProfileId,
    monitored = false,
    studioForeignId,
    studioTitle,
    releaseDate,
    visibility,
  },
  subject,
) {
  if (!rootFolderPath) {
    throw new Error(
      "whisparr-seed: no rootFolderPath given; the column is NOT NULL and a registered root is the only value the instance accepts.",
    );
  }
  const profileId = qualityProfileId ?? (await firstQualityProfileId(api));

  await container.copyFilesToContainer([
    { source: ENTITY_SEEDER_SOURCE, target: ENTITY_SEEDER_TARGET },
  ]);
  await container.exec(["chown", APP_USER, ENTITY_SEEDER_TARGET], { user: "root" });

  // As the app's own user, so the write-ahead and shared-memory files the seeder touches keep
  // belonging to the process that goes on using them.
  const written = await container.exec(
    [
      "python3",
      ENTITY_SEEDER_TARGET,
      ...subject,
      "--quality-profile-id",
      String(profileId),
      "--root-folder-path",
      rootFolderPath,
      "--monitored",
      monitored ? "true" : "false",
      ...(studioForeignId ? ["--studio-foreign-id", studioForeignId] : []),
      ...(studioTitle ? ["--studio-title", studioTitle] : []),
      ...(releaseDate ? ["--release-date", releaseDate] : []),
      ...(visibility ? ["--visibility", visibility] : []),
    ],
    { user: APP_USER },
  );
  if (written.exitCode !== 0) {
    throw new Error(
      `whisparr-seed: the seeder exited ${written.exitCode} for ${subject.join(" ").slice(0, 300)}: ${written.output}`,
    );
  }
}

/**
 * The first quality profile the instance offers, polled because a freshly started instance answers
 * this route before it has finished writing its own defaults.
 */
async function firstQualityProfileId(api) {
  const { settled, value, note } = await attemptUntil(
    async (_signal, record) => {
      const profiles = await api.get(QUALITY_PROFILE_PATH);
      record(`${profiles.status} with ${profiles.json?.length ?? "no"} profile(s)`);
      const id = profiles.json?.[0]?.id;
      return typeof id === "number" ? { value: id } : null;
    },
    { timeoutMs: READ_BACK_TIMEOUT_MS, intervalMs: 500, label: "firstQualityProfileId" },
  );
  if (!settled) {
    throw new Error(
      `whisparr-seed: GET ${QUALITY_PROFILE_PATH} last answered ${note} after ${READ_BACK_TIMEOUT_MS}ms, so no entity can be seeded: the column is NOT NULL and the instance owns the value.`,
    );
  }
  return value;
}

async function runSeeder(container, count, data, eventTypes, minutesAgo) {
  const result = await container.exec(
    [
      "python3",
      SEEDER_TARGET,
      "--count",
      String(count),
      ...(data ? ["--data", JSON.stringify(data)] : []),
      ...(eventTypes ? ["--event-types", JSON.stringify(eventTypes)] : []),
      ...(minutesAgo ? ["--minutes-ago", String(minutesAgo)] : []),
    ],
    { user: APP_USER },
  );
  if (result.exitCode !== 0) {
    throw new Error(`seedHistory: the seeder exited ${result.exitCode}: ${result.output}`);
  }
  return JSON.parse(result.output).rows;
}

/**
 * The integer-to-name rendering the instance itself produced, correlated by source title. The stored
 * integers are sparse, so a map read off the published enum would be wrong.
 */
function renderedEventTypes(written, records) {
  const byTitle = new Map(records.map((record) => [record.sourceTitle, record.eventType]));
  return Object.fromEntries(
    written
      .filter((row) => byTitle.has(row.sourceTitle))
      .map((row) => [row.eventType, byTitle.get(row.sourceTitle)]),
  );
}
