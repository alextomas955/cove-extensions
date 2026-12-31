// Writes state into a Whisparr's own database: import history, which no route creates, and
// catalogue entries, whose add route calls the vendor's metadata service.
import { join } from "node:path";
import { attemptUntil } from "@cove-extensions/e2e/poll";
import { WHISPARR_APP_USER } from "./whisparr-images.mjs";

const SEEDER_SOURCE = join(import.meta.dirname, "whisparr-seed.py");
const SEEDER_TARGET = "/opt/harness/whisparr-seed.py";

// A scene's or a movie's answer is a list of zero rows or one.
const ENTITY_READ_BACK = {
  studio: (foreignId) => `/api/v5/studio/${encodeURIComponent(foreignId)}`,
  performer: (foreignId) => `/api/v5/performer/${encodeURIComponent(foreignId)}`,
  scene: (foreignId) => `/api/v5/movie?foreignId=${encodeURIComponent(foreignId)}`,
  movie: (foreignId) => `/api/v5/movie?tmdbId=${encodeURIComponent(foreignId)}`,
};

const QUALITY_PROFILE_PATH = "/api/v5/qualityprofile";

// At least one row for each event type the seeder writes.
const DEFAULT_HISTORY_ROWS = 3;

// The API answers an empty page for a short while after a write from outside the app.
const READ_BACK_TIMEOUT_MS = 30_000;

/**
 * Writes `count` rows of import history and waits until the history API reports them. Returns the
 * name the instance gives each event type number. The API drops a history row whose library row is
 * missing, with no error.
 *
 * `data` holds one payload per row from the newest down, written to the row's `Data` column, where
 * a reported path lives.
 *
 * `eventTypes` are the stored numbers to cycle over the rows. The rows are dated a minute apart, so
 * a caller that needs one kind to be the newest names that kind alone.
 *
 * `minutesAgo` dates the newest row that many minutes before now.
 *
 * `expectedTotal` is the total to wait for. A second seed must pass the running total.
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
  const written = await runSeeder(container, {
    history: { count, data, eventTypes, minutesAgo },
  });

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

  return { eventTypeNames: renderedEventTypes(written, readBack.json.records) };
}

/**
 * Writes one studio, performer, scene or movie. A movie's `foreignId` is its TMDb number. Throws when the instance's API does not report it.
 *
 * @param {{container: import("testcontainers").StartedTestContainer, api: {get: Function},
 *          kind: "studio"|"performer"|"scene"|"movie", foreignId: string, title: string,
 *          rootFolderPath: string, monitored?: boolean,
 *          studioForeignId?: string, studioTitle?: string, releaseDate?: string,
 *          visibility?: "hidden"|"visible", afterDate?: string,
 *          overview?: string, website?: string}} options
 * @returns {Promise<object>} the entity as the instance projects it, its row id included
 */
export async function seedEntity({ container, api, kind, rootFolderPath, ...entity }) {
  if (!Object.hasOwn(ENTITY_READ_BACK, kind)) {
    throw new Error(
      `seedEntity: no resource is declared for kind "${kind}"; declared kinds are ${Object.keys(ENTITY_READ_BACK).join(", ")}.`,
    );
  }
  await seedCatalogue(container, api, rootFolderPath, { [`${kind}s`]: [entity] });

  const address = ENTITY_READ_BACK[kind](entity.foreignId);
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
 * Writes several scenes in one run, without reading them back. One {@link seedEntity} per scene is
 * too slow for a catalogue worth paging through.
 *
 * @param {{container: object, api: {get: Function},
 *          scenes: {foreignId: string, title: string, releaseDate?: string,
 *                   performers?: {foreignId: string, name: string}[]}[],
 *          rootFolderPath: string,
 *          monitored?: boolean, studioForeignId?: string, studioTitle?: string,
 *          releaseDate?: string}} options
 */
export async function seedScenes({ container, api, scenes, rootFolderPath, ...shared }) {
  await seedCatalogue(container, api, rootFolderPath, {
    scenes: scenes.map((scene) => ({ ...shared, ...scene })),
  });
}

async function seedCatalogue(container, api, rootFolderPath, rows) {
  if (!rootFolderPath) {
    throw new Error(
      "whisparr-seed: no rootFolderPath given; the column is NOT NULL and a registered root is the only value the instance accepts.",
    );
  }
  const qualityProfileId = await firstQualityProfileId(api);
  await runSeeder(container, { qualityProfileId, rootFolderPath, ...rows });
}

/** Answers with the history rows the seeder wrote. */
async function runSeeder(container, document) {
  await container.copyFilesToContainer([
    { source: SEEDER_SOURCE, target: SEEDER_TARGET, mode: 0o644 },
  ]);

  // As the app's own user, so the write-ahead and shared-memory files the seeder touches keep
  // belonging to the process that goes on using them.
  const result = await container.exec(["python3", SEEDER_TARGET, JSON.stringify(document)], {
    user: WHISPARR_APP_USER,
  });
  if (result.exitCode !== 0) {
    throw new Error(`whisparr-seed: the seeder exited ${result.exitCode}: ${result.output}`);
  }
  return JSON.parse(result.output);
}

/** Polled, because a new instance answers this route before it has written its default profiles. */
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

/**
 * The names come from the instance, because the stored numbers are sparse and do not follow the
 * order of its published enum.
 */
function renderedEventTypes(written, records) {
  const byTitle = new Map(records.map((record) => [record.sourceTitle, record.eventType]));
  return Object.fromEntries(
    written
      .filter((row) => byTitle.has(row.sourceTitle))
      .map((row) => [row.eventType, byTitle.get(row.sourceTitle)]),
  );
}
