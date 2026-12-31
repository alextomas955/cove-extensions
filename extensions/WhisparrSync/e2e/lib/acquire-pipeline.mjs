// Connects an indexer and a download client to a running Whisparr, and downloads a scene through
// them.
import { pollUntil } from "@cove-extensions/e2e/poll";

import { WHISPARR_ROOT } from "./contract.mjs";
import { SCENE_SITE, startFakeIndexer } from "./fake-indexer.mjs";
import { startQBittorrent } from "./qbittorrent-container.mjs";
import { WHISPARR_APP_USER } from "./whisparr-images.mjs";
import { changeMediaManagement, importRows, instanceRead } from "./whisparr-instance.mjs";

/** Adds a configuration built from the instance's own schema, with the named fields filled. */
async function addFromSchema(whisparrApi, resource, implementation, overrides, fieldValues) {
  const schemas = await whisparrApi.get(`/api/v5/${resource}/schema`);
  const schema = (schemas.json ?? []).find((one) => one.implementation === implementation);
  if (!schema) {
    throw new Error(
      `provisionAcquirePipeline: this instance publishes no ${resource} schema for ${implementation}.`,
    );
  }

  const created = await whisparrApi.post(`/api/v5/${resource}?forceSave=true`, {
    ...schema,
    ...overrides,
    fields: schema.fields.map((field) =>
      field.name in fieldValues ? { ...field, value: fieldValues[field.name] } : field,
    ),
  });
  if (!created.ok) {
    throw new Error(
      `provisionAcquirePipeline: adding ${implementation} answered ${created.status}: ${created.text?.slice(0, 400)}`,
    );
  }
}

const QUALITY_DEFINITION_ROUTE = "/api/v5/qualitydefinition";

/**
 * Lets Whisparr accept a small fixture file.
 *
 * The size check reads an unknown runtime as that of a feature film, so each quality's minimum goes
 * to zero and its maximum is removed.
 *
 * Linux refuses a hard link to a file that the linking user neither owns nor may write, so Whisparr
 * leaves what it imports writable.
 */
async function relaxQualityGates(whisparrApi) {
  await changeMediaManagement(whisparrApi, {
    enableMediaInfo: false,
    setPermissionsLinux: true,
    chmodFolder: "777",
  });

  const definitions = await instanceRead(
    whisparrApi,
    QUALITY_DEFINITION_ROUTE,
    "list",
    Array.isArray,
  );
  const written = await whisparrApi.put(
    `${QUALITY_DEFINITION_ROUTE}/update`,
    definitions.map((definition) => ({
      ...definition,
      minSize: 0,
      maxSize: null,
      preferredSize: null,
    })),
  );
  if (!written.ok) {
    throw new Error(
      `provisionAcquirePipeline: lifting the quality sizes answered ${written.status}: ${written.text?.slice(0, 400)}`,
    );
  }
}

/** `overrides` are members of the indexer itself, as `name` and `enableAutomaticSearch` are. */
export async function addIndexer(whisparrApi, fakeIndexer, overrides = {}) {
  // The schema turns interactive search off by default. The categories match the ones the stub
  // declares, or Whisparr drops the release.
  await addFromSchema(
    whisparrApi,
    "indexer",
    "Torznab",
    {
      name: "FakeIndexer",
      enableRss: false,
      enableInteractiveSearch: true,
      enableAutomaticSearch: true,
      priority: 1,
      ...overrides,
    },
    {
      baseUrl: fakeIndexer.urlFromWhisparr,
      apiPath: fakeIndexer.apiPath,
      apiKey: "",
      categories: [6000, 2000],
    },
  );
}

async function provisionAcquirePipeline({ whisparrApi, fakeIndexer, qbit }) {
  await addIndexer(whisparrApi, fakeIndexer);

  await addFromSchema(
    whisparrApi,
    "downloadclient",
    "QBittorrent",
    { name: "qBittorrent", enable: true, priority: 1 },
    {
      host: qbit.host,
      port: qbit.port,
      useSsl: false,
      username: "admin",
      password: "",
      movieCategory: qbit.category,
    },
  );

  await relaxQualityGates(whisparrApi);
}

/** The identity of the studio the indexer stub answers for. */
export const SITE_FOREIGN_ID = SCENE_SITE.toLowerCase().replaceAll(" ", "");

/**
 * Seeds the studio the indexer stub answers for. The instance searches for a scene by its studio
 * and date, and asks no indexer when it holds no studio under that title.
 *
 * Call it before any scene of the studio is seeded, because the instance caches its studio titles
 * once read.
 */
async function seedSite(whisparr) {
  await whisparr.seedEntity({ kind: "studio", foreignId: SITE_FOREIGN_ID, title: SCENE_SITE });
}

/** Seeds one monitored scene of that studio. Two scenes need two dates to get two releases. */
export async function seedSiteScene(whisparr, scene) {
  return await whisparr.seedEntity({
    kind: "scene",
    monitored: true,
    studioForeignId: SITE_FOREIGN_ID,
    studioTitle: SCENE_SITE,
    ...scene,
  });
}

/** Has Cove's scan leave out a folder of its library, as the guide tells users to. */
async function keepOutOfScans(container, folder) {
  await container.exec(["sh", "-c", `echo '*' > '${folder}/.coveignore'`], { user: "root" });
}

/**
 * Connects an indexer and a download client to `whisparr`, and seeds the studio the indexer answers
 * for. Answers with the indexer, and with `torrents`, which reads what the download client has.
 *
 * `dataMount` is where the instance mounts the library's volume. `cleanup` takes each container's
 * stop. `torrentName` replaces the title of the release as the name of each download.
 */
export async function startDownloads({
  isolatedCove,
  whisparr,
  cleanup,
  dataMount = WHISPARR_ROOT,
  torrentName,
}) {
  const networkName = isolatedCove.container.getNetworkNames()[0];
  // The library's volume is the only one both products mount.
  const downloadDir = `${dataMount}/.downloads`;
  await whisparr.container.exec(["mkdir", "-p", downloadDir], { user: "root" });
  await whisparr.container.exec(["chown", WHISPARR_APP_USER, downloadDir], { user: "root" });
  await keepOutOfScans(whisparr.container, downloadDir);

  const fakeIndexer = await startFakeIndexer({ networkName, torrentName });
  cleanup.push("the indexer", () => fakeIndexer.stop());
  const qbit = await startQBittorrent({
    networkName,
    dataVolume: isolatedCove.sharedVolume,
    dataMount,
    downloadDir,
  });
  cleanup.push("the download client", () => qbit.stop());
  await provisionAcquirePipeline({ whisparrApi: whisparr.api, fakeIndexer, qbit });
  await seedSite(whisparr);
  return { ...fakeIndexer, torrents: qbit.torrents };
}

/** The releases the indexer answers with for one catalogue entry. */
export async function releasesOf(instance, entryId) {
  // Interactive search, because the automatic one applies match and quality gates a synthetic
  // release cannot satisfy.
  return await pollUntil(
    async () => (await instance.get(`/api/v5/release?movieId=${String(entryId)}`)).json,
    (rows) => Array.isArray(rows) && rows.length > 0,
    { timeoutMs: 120_000, label: "the indexer answers with a release for the scene" },
  );
}

/** Has the instance hand `release` to its download client, for one catalogue entry. */
export async function grab(instance, entryId, release) {
  // With no entity named, the grab parses the title to find one and refuses a title it cannot map.
  const grabbed = await instance.post("/api/v5/release", { ...release, movieId: entryId });
  if (!grabbed.ok) {
    throw new Error(
      `grab: the grab answered ${String(grabbed.status)}: ${String(grabbed.text).slice(0, 400)}`,
    );
  }
}

/**
 * Grabs the release the indexer answers with for one catalogue entry, waits for the instance to
 * import it, and answers with the import in the instance's history.
 */
export async function download(instance, entryId) {
  const before = (await importRows(instance, entryId))[0]?.id;
  await grab(instance, entryId, (await releasesOf(instance, entryId))[0]);

  // From the history. The instance's row for the file is gone as soon as Cove moves the file out of its reach.
  return await pollUntil(
    async () => {
      // Whisparr reads its download client on a schedule of its own, which is slower than this.
      await instance.post("/api/v5/command", { name: "RefreshMonitoredDownloads" });
      return (await importRows(instance, entryId)).find((row) => row.id !== before);
    },
    (row) => row !== undefined,
    { timeoutMs: 120_000, intervalMs: 2_000, label: "Whisparr imports the completed download" },
  ).catch(async (cause) => {
    // An import Whisparr refuses stays in its queue, with the reason.
    const queue = (await instance.get("/api/v5/queue")).json?.records ?? [];
    const messages = queue.flatMap((record) => record.statusMessages ?? []);
    throw new Error(`${cause.message}\nWhisparr's queue says: ${JSON.stringify(messages)}`);
  });
}
