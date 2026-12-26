// Wires an indexer and a download client into a running Whisparr, relaxes the gates that would refuse
// a hermetic fixture, seeds the catalogue entry a grab lands on, and grabs a release for it.
import { pollUntil } from "@cove-extensions/e2e/poll";
import { WHISPARR_APP_USER } from "@cove-extensions/e2e/whisparr";

import { WHISPARR_ROOT } from "./contract.mjs";
import { SCENE_SITE, startFakeIndexer } from "./fake-indexer.mjs";
import { startQBittorrent } from "./qbittorrent-container.mjs";
import { changeMediaManagement, instanceRead, ownedFileRows } from "./whisparr-instance.mjs";

/** Posts a configuration built from the instance's own schema, filling the named fields. */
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
 * Relaxes the gates that refuse a tiny fixture.
 *
 * The size gate reads an unknown runtime as a feature-length one and expects gigabytes, so every
 * quality's floor goes to zero and its ceiling is lifted. Sample detection reads a near-zero runtime
 * as a sample and holds the import; storing no media info leaves it no runtime to judge.
 *
 * Linux refuses a hard link to a file the linking user neither owns nor may write, so the instance
 * is told to leave what it imports writable.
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

/** Adds the Torznab indexer and the qBittorrent download client, and relaxes the quality gates. */
async function provisionAcquirePipeline({ whisparrApi, fakeIndexer, qbit }) {
  // The schema's default for enableInteractiveSearch is false, and an interactive search then reports
  // no active indexers. The categories match the caps mapping the stub publishes, or the release is
  // dropped.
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
    },
    {
      baseUrl: fakeIndexer.urlFromWhisparr,
      apiPath: fakeIndexer.apiPath,
      apiKey: "",
      categories: [6000, 2000],
    },
  );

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

const SITE_FOREIGN_ID = SCENE_SITE.toLowerCase().replaceAll(" ", "");

/**
 * Seeds the studio the indexer stub answers for.
 *
 * The instance searches for a scene by its site and its date. With either one missing, or with no
 * studio held under the site's title, it asks no indexer and the search answers an empty list. The
 * studio goes before any scene of it, because the instance caches its studio titles once read.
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

/**
 * Gives an instance that mounts the library's volume at `dataMount` an indexer and a download client,
 * and the studio the indexer answers for. Answers with the indexer. `cleanup` takes each container's
 * stop.
 */
export async function startDownloads({
  isolatedCove,
  whisparr,
  cleanup,
  dataMount = WHISPARR_ROOT,
}) {
  const networkName = isolatedCove.container.getNetworkNames()[0];
  // Hidden from Cove's scan, because the library's volume is the only one the two products share.
  const downloadDir = `${dataMount}/.downloads`;
  await whisparr.container.exec(["mkdir", "-p", downloadDir], { user: "root" });
  await whisparr.container.exec(["chown", WHISPARR_APP_USER, downloadDir], { user: "root" });

  const fakeIndexer = await startFakeIndexer({ networkName });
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
  return fakeIndexer;
}

/**
 * Grabs the release the indexer answers with for one catalogue entry, waits for the instance to
 * import it, and answers with the instance's own row for the imported file.
 */
export async function download(instance, entryId) {
  const rowBefore = (await ownedFileRows(instance, entryId))[0]?.id;

  // Interactive search, because the automatic one applies match and quality gates a synthetic
  // release cannot satisfy.
  const releases = await pollUntil(
    async () => (await instance.get(`/api/v5/release?movieId=${String(entryId)}`)).json,
    (rows) => Array.isArray(rows) && rows.length > 0,
    { timeoutMs: 120_000, label: "the indexer answers with a release for the scene" },
  );
  // With no entity named, the grab parses the title to find one and refuses a title it cannot map.
  const grabbed = await instance.post("/api/v5/release", { ...releases[0], movieId: entryId });
  if (!grabbed.ok) {
    throw new Error(
      `download: the grab answered ${String(grabbed.status)}: ${String(grabbed.text).slice(0, 400)}`,
    );
  }

  return await pollUntil(
    async () => {
      // Whisparr reads its download client on a schedule of its own, which is slower than this.
      await instance.post("/api/v5/command", { name: "RefreshMonitoredDownloads" });
      return (await ownedFileRows(instance, entryId)).find((row) => row.id !== rowBefore);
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
