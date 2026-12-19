// Wires an indexer and a download client into a running Whisparr, relaxes the gates that would refuse
// a hermetic fixture, and seeds the catalogue entry a grab lands on.
import { randomUUID } from "node:crypto";

import { SCENE_RELEASE_DATE, SCENE_SITE } from "./fake-indexer.mjs";
import { changeMediaManagement, instanceRead } from "./whisparr-sync-fixtures.mjs";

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
export async function provisionAcquirePipeline({ whisparrApi, fakeIndexer, qbit }) {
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

/**
 * Declares `path` a root folder of the instance's. The directory has to be there and writable by the
 * instance.
 *
 * An entry under a folder that no declared root holds is recomposed under the root it came from, and
 * its completed download is then imported outside that folder.
 */
async function declareRootFolder(whisparrApi, path) {
  const added = await whisparrApi.post("/api/v5/rootfolder", { path });
  if (!added.ok) {
    throw new Error(
      `declareRootFolder: declaring ${path} answered ${added.status}: ${added.text?.slice(0, 400)}`,
    );
  }
}

/**
 * Seeds one monitored scene under `treeRoot`, with a studio and a date the indexer stub answers for,
 * and answers how a release for it is asked for and grabbed.
 */
export async function seedAcquirableScene({ whisparr, treeRoot, run }) {
  await declareRootFolder(whisparr.api, treeRoot);

  // The instance searches for a scene by its site and its date. With either one missing, or with no
  // studio held under the site's title, it asks no indexer and the search answers an empty list. The
  // studio goes first because the instance caches its studio titles once read.
  const studioForeignId = SCENE_SITE.toLowerCase().replaceAll(" ", "");
  await whisparr.seedEntity({ kind: "studio", foreignId: studioForeignId, title: SCENE_SITE });
  const entry = await whisparr.seedEntity({
    kind: "scene",
    foreignId: randomUUID(),
    title: `Acquire ${run}`,
    rootFolderPath: treeRoot,
    monitored: true,
    studioForeignId,
    studioTitle: SCENE_SITE,
    releaseDate: SCENE_RELEASE_DATE,
  });

  return {
    entryId: entry.id,
    folder: entry.path,
    releaseQuery: `movieId=${String(entry.id)}`,
    // With no entity named, the grab parses the title to find one and refuses a title it cannot map.
    grabFields: { movieId: entry.id },
  };
}
