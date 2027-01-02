import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";
import { visit } from "@cove-extensions/e2e/visit";

import {
  COULD_NOT_REACH_WHISPARR,
  SCOPE_FUTURE_SCENES,
  VERB_LABEL,
  mayHaveScene,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import {
  ACTION_REFRESH,
  ADD_ALL_SCENES_TO_WHISPARR,
  ADD_TO_WHISPARR_CHOOSE,
  exclusionWasRemoved,
  MISSING_MONITOR_ALL,
  sceneWasExcluded,
} from "../../../src/WhisparrSync.Ui/src/missing/missingCopy.ts";
import { test } from "../../lib/connected-fixture.mjs";
import { STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import {
  confirmAction,
  missingCards,
  missingTab,
  sceneResult,
  selectionResult,
} from "../../lib/page-steps.mjs";
import { castPerformerId, olderScenesOf, sceneIdWithFile } from "../../lib/provider-stub.mjs";
import {
  commandNamesWhenIdle,
  sceneResource,
  whisparrEntity,
} from "../../lib/whisparr-instance.mjs";
import { seedCovePerformer, seedHeldStudio } from "../../lib/whisparr-sync-fixtures.mjs";

// Longer than the server holds what Whisparr answered.
const HELD_ANSWER_BUDGET_MS = 90_000;

// Whisparr adds the scenes some time after it has the performer, and the page looks for them on an
// interval.
const ARRIVAL_BUDGET_MS = 90_000;

// The source counts the studio's scenes, and Add all scenes to Whisparr is offered only while it
// counts more than Whisparr has.
test.use({ stashdbStub: true });

const monitoredOnInstance = (instance, scenes) =>
  Promise.all(
    scenes.map(async ({ foreignId }) => (await sceneResource(instance, foreignId))?.monitored),
  );

/** Which of `scenes` are on the instance's exclusion list. */
async function excludedOnInstance(instance, scenes) {
  const { json } = await instance.get("/api/v5/exclusions");
  return scenes.map(({ foreignId }) => json.some((entry) => entry.foreignId === foreignId));
}

test("the tab is on the studio and performer pages, and its presses reach the instance", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance, run, whisparr } = connected;

  // An identifier the real source does not know, so the read that Add all scenes to Whisparr starts
  // brings in nothing.
  const remoteId = randomUUID();
  const { studio, catalogue } = await seedHeldStudio(api, whisparr, {
    name: `Held Studio ${run}`,
    remoteId,
    sceneCount: 3,
  });
  const performer = await seedCovePerformer(api, { name: `Performer ${run}` });

  await visit(
    page,
    `${baseUrl}/performer/${String(performer.id)}`,
    missingTab(page),
    "the performer detail page",
  );
  await visit(
    page,
    `${baseUrl}/studio/${String(studio.id)}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();
  const cards = missingCards(page);
  await expect(cards).toHaveCount(catalogue.length);
  const cardOf = (scene) => cards.filter({ hasText: scene.title });
  for (const scene of catalogue) {
    await expect(cardOf(scene).getByText("Unmonitored", { exact: true })).toBeVisible();
  }

  const [pressed, ...others] = catalogue;
  await cardOf(pressed)
    .getByRole("button", { name: /^Monitor / })
    .click();
  await expect.poll(() => monitoredOnInstance(instance, catalogue)).toEqual([true, false, false]);
  await expect(cardOf(pressed).getByText("Monitored", { exact: true })).toBeVisible();

  for (const scene of others) {
    await cardOf(scene)
      .getByRole("button", { name: `Select ${scene.title}` })
      .click();
  }
  await expect(page.getByText("2 selected", { exact: true })).toBeVisible();
  await page.getByRole("button", { name: "Monitor", exact: true }).click();
  await page.getByRole("dialog").getByRole("button", { name: "Monitor", exact: true }).click();
  await expect.poll(() => monitoredOnInstance(instance, catalogue)).toEqual([true, true, true]);
  await expect(page.getByText(/^\d+ selected$/)).toHaveCount(0);

  // The second flag is what keeps Whisparr from wanting every scene of the studio.
  const studioFlags = async () => {
    const held = await whisparrEntity(instance, "studio", remoteId);
    return { monitored: held?.monitored, newItems: held?.whisparrMonitorNewItems };
  };
  expect(await studioFlags()).toEqual({ monitored: false, newItems: true });
  await page.getByRole("button", { name: ADD_ALL_SCENES_TO_WHISPARR, exact: true }).click();
  await expect.poll(studioFlags).toEqual({ monitored: true, newItems: false });
});

test("a scene whose file is in the library under a video without an ID is not monitored until the user says so", async ({
  page,
  baseUrl,
  connected,
  isolatedCove,
}) => {
  const { api, instance, remoteId, run, studio, studioName, whisparr } = connected;
  const button = (name) => page.getByRole("button", { name, exact: true });

  const filePath = await placeVideoUnregistered(isolatedCove, {
    destPath: `${isolatedCove.sharedPath}/Road camp ${run}.mp4`,
  });
  // Cove makes no oshash for a file as small as the test video.
  await isolatedCove.container.exec(["truncate", "-s", "256K", filePath], { user: "root" });
  const { json: video } = await api.post("/api/videos/from-file", { filePath });
  const [file] = video.files;
  const oshash = file.fingerprints.find(({ type }) => type === "oshash")?.value;
  expect(oshash, "Cove made no oshash for the video").toBeTruthy();

  const owned = { foreignId: sceneIdWithFile(oshash), title: `Owned Scene ${run}` };
  const other = { foreignId: randomUUID(), title: `Other Scene ${run}` };
  await whisparr.seedScenes({
    scenes: [owned, other],
    studioForeignId: remoteId,
    studioTitle: studioName,
  });

  const message = selectionResult(page, mayHaveScene(video.title || file.basename, "StashDB"));
  const openTheTab = async () => {
    await visit(
      page,
      `${baseUrl}/studio/${String(studio.id)}`,
      missingTab(page),
      "the studio detail page",
    );
    await missingTab(page).click();
    await expect(missingCards(page)).toHaveCount(2);
  };
  await openTheTab();

  await button(`Monitor ${owned.title} in Whisparr`).click();
  await expect(message).toBeVisible();
  expect(await monitoredOnInstance(instance, [owned])).toEqual([false]);
  await button(`Search for ${owned.title}`).click();
  await expect(button(`Search anyway for ${owned.title}`)).toBeVisible();

  await message.getByRole("link").click();
  await expect(page).toHaveURL(new RegExp(`/video/${String(video.id)}(?:[?#]|$)`));

  await openTheTab();
  for (const { title } of [owned, other]) await button(`Select ${title}`).click();
  await button(VERB_LABEL.monitor).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: VERB_LABEL.monitor, exact: true })
    .click();
  await expect(
    page.getByText(
      "1 scene monitored. 1 skipped because you may already have it. To see the video, select Monitor on the card.",
      { exact: true },
    ),
  ).toBeVisible();
  expect(await monitoredOnInstance(instance, [owned, other])).toEqual([false, true]);

  await button(`Monitor ${owned.title} in Whisparr`).click();
  await button(`Monitor anyway ${owned.title} in Whisparr`).click();
  await expect(missingCards(page).getByText("Monitored", { exact: true })).toHaveCount(2);
  await expect(message).toHaveCount(0);
  expect(await monitoredOnInstance(instance, [owned])).toEqual([true]);
});

test("the list filtered to a year keeps it over a reload, and Monitor all listed takes only that year", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { instance, remoteId, run, studio, studioName, whisparr } = connected;
  const button = (name) => page.getByRole("button", { name, exact: true });
  const cards = missingCards(page);

  const dates = ["2024-01-01", "2024-12-31", "2023-06-15", undefined];
  const scenes = dates.map((releaseDate) => ({
    foreignId: randomUUID(),
    title: `Scene of ${releaseDate ?? "no date"} ${run}`,
    ...(releaseDate === undefined ? {} : { releaseDate }),
  }));
  await whisparr.seedScenes({ scenes, studioForeignId: remoteId, studioTitle: studioName });

  await visit(
    page,
    `${baseUrl}/studio/${String(studio.id)}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();
  await expect(cards).toHaveCount(4);

  await button("Filters").click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("tab", { name: "Year", exact: true }).click();
  const years = dialog.getByRole("combobox");
  await expect(years.getByRole("option")).toHaveText(["Select...", "2024", "2023"]);
  await years.selectOption("2024");
  await dialog.getByRole("button", { name: "Apply", exact: true }).click();
  await expect(cards).toHaveCount(2);
  await expect(page).toHaveURL((url) => url.searchParams.get("wsmFilters") === "year:2024");

  await page.reload();
  await missingTab(page).click();
  await expect(button("Remove filter: Year")).toBeVisible();
  await expect(cards).toHaveCount(2);

  await button(MISSING_MONITOR_ALL).click();
  await dialog.getByRole("button", { name: MISSING_MONITOR_ALL, exact: true }).click();
  await expect(cards.getByText("Monitored", { exact: true })).toHaveCount(2);
  expect(await monitoredOnInstance(instance, scenes)).toEqual([true, true, false, false]);

  await button("Remove filter: Year").click();
  await expect(cards).toHaveCount(4);
});

test("a performer's list filtered to a studio has only its scenes, and Monitor all listed takes only those", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance, run, whisparr } = connected;
  const button = (name) => page.getByRole("button", { name, exact: true });
  const cards = missingCards(page);

  const foreignId = randomUUID();
  const performer = await seedCovePerformer(api, {
    name: `Two Studios ${run}`,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: foreignId }],
  });
  await whisparr.seedEntity({ kind: "performer", foreignId, title: `Two Studios ${run}` });
  const northId = randomUUID();
  const studios = [
    { studioForeignId: northId, studioTitle: "North Films" },
    { studioForeignId: northId, studioTitle: "North Films" },
    { studioForeignId: randomUUID(), studioTitle: "Arbor Films" },
    {},
  ];
  const scenes = studios.map((studio, at) => ({
    foreignId: randomUUID(),
    title: `Scene ${String(at)} ${run}`,
    performers: [{ foreignId, name: `Two Studios ${run}` }],
    ...studio,
  }));
  await whisparr.seedScenes({ scenes });

  await visit(
    page,
    `${baseUrl}/performer/${String(performer.id)}`,
    missingTab(page),
    "the performer detail page",
  );
  await missingTab(page).click();
  await expect(cards).toHaveCount(4);

  await button("Filters").click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("tab", { name: "Studio", exact: true }).click();
  const offered = dialog.getByRole("option");
  await expect(offered).toHaveText(["Arbor Films", "North Films"]);
  await offered.getByText("North Films", { exact: true }).click();
  await dialog.getByRole("button", { name: "Apply", exact: true }).click();
  await expect(cards).toHaveCount(2);

  await button(MISSING_MONITOR_ALL).click();
  await dialog.getByRole("button", { name: MISSING_MONITOR_ALL, exact: true }).click();
  await expect(cards.getByText("Monitored", { exact: true })).toHaveCount(2);
  expect(await monitoredOnInstance(instance, scenes)).toEqual([true, true, false, false]);
});

test("a scene excluded on the tab is unmonitored and excluded in Whisparr, and comes back from the Excluded list", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance, run, whisparr } = connected;
  const { studio, catalogue } = await seedHeldStudio(api, whisparr, {
    name: `Held Studio ${run}`,
    remoteId: randomUUID(),
    sceneCount: 3,
  });
  const [first, ...others] = catalogue;
  const button = (name) => page.getByRole("button", { name, exact: true });
  const cards = missingCards(page);

  await visit(
    page,
    `${baseUrl}/studio/${String(studio.id)}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();
  await expect(cards).toHaveCount(3);
  await button(`Monitor ${first.title} in Whisparr`).click();
  await expect(cards.getByText("Monitored", { exact: true })).toHaveCount(1);

  await test.step("exclude one from its card, and two from the selection bar", async () => {
    await button(`Exclude ${first.title} in Whisparr`).click();
    await confirmAction(page, VERB_LABEL.exclude);
    await expect(sceneResult(page, first.title, sceneWasExcluded(first.title))).toBeVisible();
    await expect(cards).toHaveCount(2);
    expect(await excludedOnInstance(instance, catalogue)).toEqual([true, false, false]);
    expect(await monitoredOnInstance(instance, [first])).toEqual([false]);

    for (const { title } of others) await button(`Select ${title}`).click();
    await button(VERB_LABEL.exclude).click();
    await page
      .getByRole("dialog")
      .getByRole("button", { name: VERB_LABEL.exclude, exact: true })
      .click();
    await expect(cards).toHaveCount(0);
    expect(await excludedOnInstance(instance, catalogue)).toEqual([true, true, true]);
  });

  await test.step("bring one back from its card, and the others from the selection bar", async () => {
    await button("Filters").click();
    const dialog = page.getByRole("dialog");
    await dialog.getByRole("tab", { name: "Status", exact: true }).click();
    await dialog.getByRole("combobox").selectOption({ label: "Excluded" });
    await dialog.getByRole("button", { name: "Apply", exact: true }).click();
    await expect(cards.getByText("Excluded", { exact: true })).toHaveCount(3);

    await button(`Remove exclusion of ${first.title} in Whisparr`).click();
    await expect(sceneResult(page, first.title, exclusionWasRemoved(first.title))).toBeVisible();
    await expect(cards).toHaveCount(2);
    expect(await excludedOnInstance(instance, catalogue)).toEqual([false, true, true]);

    for (const { title } of others) await button(`Select ${title}`).click();
    await button(VERB_LABEL.removeExclusion).click();
    await expect(cards).toHaveCount(0);
    expect(await excludedOnInstance(instance, catalogue)).toEqual([false, false, false]);

    await button("Clear filters").first().click();
    await expect(cards.getByText("Unmonitored", { exact: true })).toHaveCount(3);
    expect(await monitoredOnInstance(instance, catalogue)).toEqual([false, false, false]);
  });
});

test("the tab says once that Whisparr is down", async ({ page, baseUrl, connected }) => {
  const { api, run, whisparr } = connected;
  const { studio } = await seedHeldStudio(api, whisparr, {
    name: `Held Studio ${run}`,
    remoteId: randomUUID(),
    sceneCount: 1,
  });
  const cards = missingCards(page);
  await visit(
    page,
    `${baseUrl}/studio/${String(studio.id)}`,
    missingTab(page),
    "the studio detail page",
  );
  await missingTab(page).click();
  await expect(cards).toHaveCount(1);

  await whisparr.stop();
  // The server holds its last answers for a time, so each Refresh can still answer from them.
  // Each look at the page is short, so that Refresh is pressed again soon.
  await expect(async () => {
    await page.getByRole("button", { name: ACTION_REFRESH, exact: true }).click();
    await expect(page.getByText(COULD_NOT_REACH_WHISPARR)).toHaveCount(1, { timeout: 5_000 });
  }).toPass({ timeout: HELD_ANSWER_BUDGET_MS });
  await expect(page.getByRole("alert")).toHaveCount(1);
  await expect(cards).toHaveCount(0);
});

test("a performer added from its own tab for new releases lists its older scenes there, unmonitored", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance, run } = connected;
  const foreignId = castPerformerId(run);
  const performer = await seedCovePerformer(api, {
    name: `Cast Performer ${run}`,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: foreignId }],
  });
  await visit(
    page,
    `${baseUrl}/performer/${String(performer.id)}`,
    missingTab(page),
    "the performer detail page",
  );
  await missingTab(page).click();
  await page.getByRole("button", { name: ADD_TO_WHISPARR_CHOOSE, exact: true }).click();
  await page.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES, exact: true }).click();
  await confirmAction(page, SCOPE_FUTURE_SCENES);

  await expect
    .poll(async () => {
      const held = await whisparrEntity(instance, "performer", foreignId);
      return { monitored: held?.monitored, newItems: held?.whisparrMonitorNewItems };
    })
    .toEqual({ monitored: true, newItems: true });
  const older = olderScenesOf(foreignId);
  await expect(missingCards(page)).toHaveCount(older.length, { timeout: ARRIVAL_BUDGET_MS });
  await expect(missingCards(page).getByText("Unmonitored", { exact: true })).toHaveCount(
    older.length,
  );
  await commandNamesWhenIdle(instance);
  for (const sceneId of older) {
    expect((await sceneResource(instance, sceneId))?.monitored).toBe(false);
  }
});
