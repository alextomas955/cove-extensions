// Every case drives a fixture extensions/catalog.json in a temp dir and injects the document-to-types
// step, so this file needs nothing installed - the property the catalog-validation job depends on.
//
// The fixture entry's names deliberately differ from any real extension's, so a passing case proves
// the resolution came from the catalog rather than from a name baked into the generator.
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";

import { generateWireTypes } from "./generate-wire-types.mjs";

const ID = "com.example.fixture";
const NAME = "Fixture";
const EXT_PATH = "extensions/" + NAME;
const UI_PATH = EXT_PATH + "/src/" + NAME + ".Ui";
const DOC_PATH = EXT_PATH + "/wire/openapi.json"; // derived, never declared in the catalog

function fixtureRoot({
  manifest = { jsBundle: "index.mjs" },
  writeDocument = true,
  paths = {},
} = {}) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "generate-wire-types-"));
  const catalogEntry = { name: NAME, id: ID, path: EXT_PATH, tagPrefix: "fixture/" };
  const manifestDir = path.join(root, EXT_PATH, "src", NAME);
  fs.mkdirSync(manifestDir, { recursive: true });
  fs.writeFileSync(path.join(manifestDir, "extension.json"), JSON.stringify(manifest));
  fs.writeFileSync(
    path.join(root, "extensions", "catalog.json"),
    JSON.stringify({ schemaVersion: 1, extensions: [catalogEntry] }, null, 2),
  );
  if (writeDocument) {
    fs.mkdirSync(path.join(root, EXT_PATH, "wire"), { recursive: true });
    fs.writeFileSync(path.join(root, DOC_PATH), JSON.stringify({ openapi: "3.1.1", paths }));
  }
  return root;
}

function recordingGenerate() {
  const calls = [];
  return {
    calls,
    generate: (step) => {
      calls.push(step);
      // The real step makes the directory it writes.
      fs.mkdirSync(step.outputPath, { recursive: true });
      return Promise.resolve();
    },
  };
}

function silent() {
  const lines = [];
  return { lines, log: (line) => lines.push(line) };
}

test("an entry with a UI is generated from, with the document as input and the UI's wire module as output", async () => {
  const root = fixtureRoot();
  try {
    const { calls, generate } = recordingGenerate();
    const { lines, log } = silent();

    const result = await generateWireTypes({ root, generate, log });

    assert.deepEqual(result.failures, []);
    assert.equal(calls.length, 1);

    // The arguments, not merely that it was called: a call count passes just as happily when the
    // generator is pointed at the wrong document or writes to the wrong path.
    assert.equal(calls[0].documentPath, path.join(root, DOC_PATH));
    assert.equal(calls[0].outputPath, path.join(root, UI_PATH, "src", "wire"));
    // The plugin list, not merely that one was passed: the client entry names the
    // module that binds the host's authenticated fetch, and without it the generated client would
    // call `fetch` directly and every request would answer 401.
    assert.deepEqual(
      calls[0].plugins.map((plugin) => (typeof plugin === "string" ? plugin : plugin.name)),
      ["@hey-api/typescript", "@hey-api/client-fetch", "@hey-api/sdk", "@tanstack/react-query"],
    );
    const clientPlugin = calls[0].plugins.find(
      (plugin) => typeof plugin !== "string" && plugin.name === "@hey-api/client-fetch",
    );
    assert.equal(clientPlugin.runtimeConfigPath, "@cove-extensions/ui-shared/extensionRequest");
    assert.equal(calls[0].entry.id, ID);

    assert.match(lines.join("\n"), /Examined 1 catalog entry; generated from 1 of 1/);
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
});

test("each route is written with its method, its path after the prefix and its answer", async () => {
  const url = `/api/extensions/${ID}/things/{id}`;
  const root = fixtureRoot({
    paths: {
      [url]: { get: { operationId: "FixtureGetThing" }, put: { operationId: "FixtureSaveThing" } },
    },
  });
  try {
    const { generate } = recordingGenerate();
    await generateWireTypes({ root, generate, log: () => {} });

    const written = fs.readFileSync(path.join(root, UI_PATH, "src/wire/routes.gen.ts"), "utf8");
    assert.deepEqual(
      written.split("\n").filter((line) => line.startsWith("  | ")),
      [
        '  | { method: "GET"; path: "things/{id}"; answer: Wire.FixtureGetThingResponse }',
        '  | { method: "PUT"; path: "things/{id}"; answer: Wire.FixtureSaveThingResponse }',
      ],
    );
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
});

test("a catalog whose entries have no UI says so rather than exiting quietly", async () => {
  const root = fixtureRoot({ manifest: {} });
  try {
    const { calls, generate } = recordingGenerate();
    const { lines, log } = silent();

    const result = await generateWireTypes({ root, generate, log });

    assert.equal(result.ok, true);
    assert.equal(calls.length, 0);
    assert.match(lines.join("\n"), /no entry has a UI/);
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
});

test("a UI entry whose document does not exist fails, naming the entry and the path", async () => {
  const root = fixtureRoot({ writeDocument: false });
  try {
    const { calls, generate } = recordingGenerate();
    const result = await generateWireTypes({ root, generate, log: () => {} });

    assert.equal(result.ok, false);
    assert.equal(calls.length, 0);
    assert.equal(result.failures.length, 1);
    assert.match(result.failures[0], new RegExp(ID));
    assert.match(result.failures[0], /extensions\/Fixture\/wire\/openapi\.json/);
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
});

test("--extension scopes the run to one entry, and an unknown id is a failure", async () => {
  const root = fixtureRoot();
  try {
    const scoped = recordingGenerate();
    const hit = await generateWireTypes({
      root,
      extension: ID,
      generate: scoped.generate,
      log: () => {},
    });
    assert.equal(hit.ok, true);
    assert.equal(scoped.calls.length, 1);

    const missed = recordingGenerate();
    const miss = await generateWireTypes({
      root,
      extension: "com.example.absent",
      generate: missed.generate,
      log: () => {},
    });
    assert.equal(miss.ok, false);
    assert.equal(missed.calls.length, 0);
    assert.match(miss.failures[0], /no catalog entry matches id\/name: com\.example\.absent/);
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
});
