// Wires an indexer and a download client into a running Whisparr, and relaxes the two gates that
// would refuse a hermetic fixture.
//
// Everything goes through Whisparr's own /api/v5. The indexer and download-client hosts are the
// container aliases, which is what Whisparr can reach over the shared network - never a mapped host
// port, and never host.docker.internal.
//
// It also seeds the catalogue entry a grab lands on.
import { randomUUID } from "node:crypto";

import { pollUntil } from "@cove-extensions/e2e/poll";

import { dateSeededScene, SCENE_SITE } from "./seed-scene.mjs";

const CATALOGUE_BUDGET_MS = 60_000;

/**
 * Posts a schema-derived configuration, filling the named fields.
 *
 * Derived from the instance's own schema rather than written out here: a body assembled from a list
 * in this file would be a second declaration of a field set the instance already publishes.
 */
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
  return created.json;
}

/**
 * Relaxes the gates that refuse a tiny fixture, so what a spec measures is the import rather than a
 * quality decision, and leaves what the instance imports readable and writable by the other product.
 *
 * Two were live blockers. `AcceptableSizeSpecification` reads an unknown runtime as a feature-length
 * one and expects gigabytes, so a sub-megabyte file is "too small"; every quality definition's floor
 * goes to zero and its ceiling is lifted. `DetectSample` reads a near-zero runtime as a sample and
 * holds the import in `importPending`; storing no media info leaves it no runtime to judge.
 *
 * The permission setting is the third. Linux refuses a hard link to a file the linking user neither
 * owns nor may write, so an imported file left at the instance user's default mode cannot be given a
 * second name by anything else, whatever the directory allows. An installation arranges that with a
 * shared group; here the instance is told to leave what it imports writable.
 */
async function relaxQualityGates(whisparrApi) {
  const media = await whisparrApi.get("/api/v5/config/mediamanagement");
  if (media.ok) {
    await whisparrApi.put("/api/v5/config/mediamanagement", {
      ...media.json,
      enableMediaInfo: false,
      setPermissionsLinux: true,
      chmodFolder: "777",
    });
  }

  const definitions = await whisparrApi.get("/api/v5/qualitydefinition");
  if (definitions.ok) {
    await whisparrApi.put(
      "/api/v5/qualitydefinition/update",
      (definitions.json ?? []).map((definition) => ({
        ...definition,
        minSize: 0,
        maxSize: null,
        preferredSize: null,
      })),
    );
  }
}

/**
 * Adds the Torznab indexer and the qBittorrent download client, and relaxes the quality gates.
 *
 * @param {{ whisparrApi: object, fakeIndexer: object, qbit: object }} options
 * @returns {Promise<{ indexerId: number, downloadClientId: number }>}
 */
export async function provisionAcquirePipeline({ whisparrApi, fakeIndexer, qbit }) {
  // enableInteractiveSearch must be true: the schema default is false, and an interactive search then
  // reports "0 active indexers". The categories match the caps mapping the stub publishes, or the
  // release is dropped as "no results in the configured categories".
  const indexer = await addFromSchema(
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

  const client = await addFromSchema(
    whisparrApi,
    "downloadclient",
    "QBittorrent",
    { name: "qBittorrent", enable: true, priority: 1 },
    {
      host: "qbittorrent",
      port: 8080,
      useSsl: false,
      username: "admin",
      password: "",
      movieCategory: qbit.category,
    },
  );

  await relaxQualityGates(whisparrApi);

  return { indexerId: indexer.id, downloadClientId: client.id };
}

/**
 * Declares `treeRoot` a root folder of the instance's, so an entry seeded under it stays under it.
 *
 * The seeder writes the entry's folder column as a path below the root it is given, and the column
 * has to be below a root the instance declares. Measured on a live instance: an entry moved into the tree afterwards is recomposed under the root it came from,
 * and the completed download is then imported outside the tree. Declaring the root first is what
 * removes that recomposition, and it leaves the instance in the state the extension's own
 * registration leaves it in - an entry whose folder is inside the tree.
 *
 * The directory has to be there and writable by the instance before this is called.
 */
async function declareRootFolder(whisparrApi, path) {
  const declared = await whisparrApi.get("/api/v5/rootfolder");
  if ((declared.json ?? []).some((one) => one.path === path)) {
    return;
  }

  const added = await whisparrApi.post("/api/v5/rootfolder", { path });
  if (!added.ok) {
    throw new Error(
      `declareRootFolder: declaring ${path} answered ${added.status}: ${added.text?.slice(0, 400)}`,
    );
  }
}

/**
 * Seeds one scene the instance's indexer query can answer for, and answers how a release for it is
 * asked for and grabbed.
 *
 * Seeded into the instance's datastore rather than added through its API: an add resolves the
 * foreign id against a hosted metadata service, which a sealed run does not reach.
 *
 * `treeRoot` seeds the entry under the tree instead of under the plain root folder, which is where
 * a completed download is then imported. Left out, the entry is seeded under `rootFolder`.
 *
 * @param {{ whisparr: object, rootFolder: string, treeRoot?: string, run: string }} options
 * @returns {Promise<{ entryId: number, folder: string, releaseQuery: string, grabFields: object }>}
 */
export async function seedAcquirableScene({ whisparr, rootFolder, treeRoot, run }) {
  const instance = whisparr.api;
  const remoteId = randomUUID();
  const seededUnder = treeRoot ?? rootFolder;
  if (treeRoot !== undefined) {
    await declareRootFolder(instance, treeRoot);
  }

  // The instance builds a scene's query from a studio it holds under the scene's site title, and
  // with none it asks no indexer: its default search settings never query by the scene's own title.
  // Seeded before any search, because the instance caches its studio titles once read. The
  // identifier is the one the dater writes onto the scene.
  await whisparr.seedEntity({
    kind: "studio",
    foreignId: SCENE_SITE.toLowerCase().replaceAll(" ", ""),
    title: SCENE_SITE,
  });
  await whisparr.seedEntity({
    kind: "scene",
    foreignId: remoteId,
    title: `Acquire ${run}`,
    rootFolderPath: seededUnder,
    monitored: true,
  });

  // The two facts the instance searches by. Without them the interactive search answers an empty
  // list having asked no indexer anything, which reads exactly like an indexer that is not working.
  await dateSeededScene(whisparr.container, remoteId);

  const rows = await pollUntil(
    async () => (await instance.get("/api/v5/movie")).json,
    (movies) => (movies ?? []).some((one) => one.foreignId === remoteId),
    { timeoutMs: CATALOGUE_BUDGET_MS, label: "the seeded scene is a row the instance lists" },
  );
  const movie = rows.find((one) => one.foreignId === remoteId);
  return {
    entryId: movie.id,
    folder: movie.path,
    releaseQuery: `movieId=${String(movie.id)}`,
    // The whole release resource back with the entity named on it. The controller parses the title
    // to find one when none is given, and refuses a release whose title it cannot map. Naming it is
    // what the interactive search does when a person picks a row.
    grabFields: { movieId: movie.id },
  };
}
