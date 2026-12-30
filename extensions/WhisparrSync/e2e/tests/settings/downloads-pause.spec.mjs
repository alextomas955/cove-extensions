import { expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { addIndexer } from "../../lib/acquire-pipeline.mjs";
import { test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, SETTINGS_ROUTE } from "../../lib/contract.mjs";
import { startFakeIndexer } from "../../lib/fake-indexer.mjs";
import {
  changeIndexerSettings,
  commandNamesWhenIdle,
  indexerSettings,
  instanceRead,
  searching,
} from "../../lib/whisparr-instance.mjs";
import { seedScene } from "../../lib/whisparr-sync-fixtures.mjs";

const PAUSE_ROUTE = extensionRoute("downloads/pause");
const RESUME_ROUTE = extensionRoute("downloads/resume");
const HEALTH_ROUTE = extensionRoute("whisparr-health");

// Whisparr's own words, which the extension leaves out while the downloads are paused.
const NO_AUTOMATIC_SEARCH = /No indexers available with Automatic Search enabled/;

const indexersOf = (instance) => instanceRead(instance, "/api/v5/indexer", "list", Array.isArray);

const automaticSearchOf = async (instance) =>
  Object.fromEntries(
    (await indexersOf(instance)).map((indexer) => [indexer.name, indexer.enableAutomaticSearch]),
  );

/** Changes the indexer as Whisparr's own page does. */
async function changeIndexer(instance, name, change) {
  const indexer = (await indexersOf(instance)).find((one) => one.name === name);
  const written = await instance.put(`/api/v5/indexer/${String(indexer.id)}?forceSave=true`, {
    ...indexer,
    ...change,
  });
  expect(written.ok, `Whisparr answered: ${written.text}`).toBe(true);
}

test("a pause turns off the feed and every automatic search, refuses Cove's own searches, and a resume puts each setting back", async ({
  isolatedCove,
  connected,
}) => {
  const { api, cleanup, instance, whisparr } = connected;
  const indexer = await startFakeIndexer({
    networkName: isolatedCove.container.getNetworkNames()[0],
  });
  cleanup.push("the indexer", () => indexer.stop());
  await addIndexer(instance, indexer, { name: "Harbour Index" });
  await addIndexer(instance, indexer, { name: "Lantern Index" });
  await addIndexer(instance, indexer, {
    name: "Quiet Index (Prowlarr)",
    enableAutomaticSearch: false,
  });
  await changeIndexerSettings(instance, { rssSyncInterval: 45 });
  const settingsBefore = await indexerSettings(instance);
  const scene = await seedScene(api, "Cove E2E Paused Scene", { whisparr, monitored: true });

  const press = async (route) => {
    const answered = await api.post(route, {});
    expect(answered.status, `POST ${route} answered: ${answered.text}`).toBe(200);
    return answered.json;
  };
  const pauseRead = async () => (await api.get(PAUSE_ROUTE)).json;

  expect(await pauseRead()).toMatchObject({
    state: "running",
    pausedAtUtc: null,
    readsNewReleases: true,
    searchesAutomatically: true,
    hasProwlarrIndexer: true,
  });

  await test.step("the pause turns off what was on, and Whisparr holds it", async () => {
    expect(await press(PAUSE_ROUTE)).toMatchObject({
      outcome: "done",
      pause: { state: "paused", readsNewReleases: false, searchesAutomatically: false },
    });
    expect(await indexerSettings(instance)).toEqual({ ...settingsBefore, rssSyncInterval: 0 });
    expect(await automaticSearchOf(instance)).toEqual({
      "Harbour Index": false,
      "Lantern Index": false,
      "Quiet Index (Prowlarr)": false,
    });
  });

  await test.step("Whisparr warns about the pause, and Cove leaves that warning out", async () => {
    await pollUntil(
      async () => {
        await instance.post("/api/v5/command", { name: "CheckHealth" });
        return await instanceRead(instance, "/api/v5/health", "list", Array.isArray);
      },
      (messages) => messages.some(({ message }) => NO_AUTOMATIC_SEARCH.test(message)),
      { timeoutMs: 60_000, label: "Whisparr to warn that no indexer searches by itself" },
    );
    const health = await api.get(HEALTH_ROUTE);
    expect(health.json?.outcome, health.text).toBe("read");
    expect(health.text).not.toMatch(NO_AUTOMATIC_SEARCH);
  });

  await test.step("a search from Cove is refused, and Whisparr is asked for none", async () => {
    const searched = await api.post(extensionRoute(`scene/${String(scene.id)}/search`), {});
    expect(searched.json, searched.text).toMatchObject({
      refusal: { kind: "downloadsPaused" },
      searchIsWithWhisparr: false,
    });
    expect(searching(await commandNamesWhenIdle(instance))).toEqual([]);
  });

  await test.step("the pause stays through a save of another address and back", async () => {
    const { pausedAtUtc } = await pauseRead();
    const { address } = (await api.get(SETTINGS_ROUTE)).json.connection;
    const save = async (connection) => {
      const saved = await api.put(SETTINGS_ROUTE, { connection });
      expect(saved.status, saved.text).toBe(200);
    };

    await save({ address: "http://harbour.invalid:6969", keyWrite: "keep" });
    expect(await pauseRead()).toMatchObject({ state: "notRead", pausedAtUtc });

    await save({ address, keyWrite: "replace", apiKey: whisparr.apiKey });
    expect(await pauseRead()).toMatchObject({ state: "paused", pausedAtUtc });
  });

  await test.step("an indexer that searches again makes the pause not complete, and another pause stops it", async () => {
    await changeIndexer(instance, "Harbour Index", { enableAutomaticSearch: true });
    expect(await pauseRead()).toMatchObject({
      state: "partlyPaused",
      readsNewReleases: false,
      searchesAutomatically: true,
    });
    expect(await press(PAUSE_ROUTE)).toMatchObject({ outcome: "done", pause: { state: "paused" } });
  });

  await test.step("the resume puts the interval back, and leaves off the indexer that was off", async () => {
    expect(await press(RESUME_ROUTE)).toMatchObject({
      outcome: "done",
      pause: { state: "running", pausedAtUtc: null },
    });
    expect(await indexerSettings(instance)).toEqual(settingsBefore);
    expect(await automaticSearchOf(instance)).toEqual({
      "Harbour Index": true,
      "Lantern Index": true,
      "Quiet Index (Prowlarr)": false,
    });
    const searched = await api.post(extensionRoute(`scene/${String(scene.id)}/search`), {});
    expect(searched.json, searched.text).toMatchObject({
      refusal: { kind: "none" },
      searchIsWithWhisparr: true,
    });
  });
});
