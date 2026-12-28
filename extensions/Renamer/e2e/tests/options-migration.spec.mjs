// The conversion of rules stored by name into rules by id, on a real Cove. The read of the library must pass
// Cove's permission filters, which exist only on PostgreSQL.
import { test as base, isolatedHarnessFixtures } from "@cove-extensions/e2e";
import {
  expect,
  pollUntil,
  seedVideo,
  storedOptions,
  RENAMER_EXTENSION,
  EXTENSION_ID,
  ROUTE,
} from "../lib/renamer-fixtures.mjs";
import { renameVideos } from "../lib/job-steps.mjs";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";

// Its own Cove, because the conversion runs only once for each install.
const test = base.extend(isolatedHarnessFixtures(RENAMER_EXTENSION));

function card(page, title) {
  return page.getByRole("region", { name: title, exact: true });
}

// A matching element that contains another one is not a field.
const FIELD_SELECTOR = "label:not(:has(label, fieldset)), fieldset:not(:has(label, fieldset))";

/** Two fields share the Performers card and two share the Tags card, so the card alone is not enough. */
function field(scope, label) {
  return scope.locator(FIELD_SELECTOR).filter({ hasText: label });
}

test("a legacy blob stored before the host starts converts at initialize, and the panel renders the surviving rules as entity names", async ({
  page,
  isolatedHarness,
  api,
}) => {
  // Two starts of Cove and a run in the browser.
  test.setTimeout(360_000);

  const stamp = Date.now();

  const names = {
    tagKeep: `Qzmig Keep Tag ${stamp}`,
    // In this order, because the conversion keeps the lowest id.
    caseFirst: `qzmig case performer ${stamp}`,
    caseSecond: `QZMIG CASE PERFORMER ${stamp}`,
    tagRoute: `Qzmig Route Tag ${stamp}`,
    tagExclude: `Qzmig Exclude Tag ${stamp}`,
    performerKeep: `Qzmig Keep Performer ${stamp}`,
    performerBlock: `Qzmig Block Performer ${stamp}`,
  };
  // Never created. A rule can name something the library no longer has.
  const vanishedTag = `Qzmig Vanished Tag ${stamp}`;

  const ids = {};
  for (const key of ["tagKeep", "tagRoute", "tagExclude"]) {
    const created = await api.post("/api/tags", { name: names[key] });
    expect(
      created.ok,
      `POST /api/tags "${names[key]}" answered ${created.status}: ${created.text}`,
    ).toBe(true);
    ids[key] = created.json.id;
  }
  for (const key of ["performerKeep", "performerBlock"]) {
    const created = await api.post("/api/performers", { name: names[key] });
    expect(
      created.ok,
      `POST /api/performers "${names[key]}" answered ${created.status}: ${created.text}`,
    ).toBe(true);
    ids[key] = created.json.id;
  }
  // Cove holds two performers with one name only when their disambiguations differ.
  for (const key of ["caseFirst", "caseSecond"]) {
    const created = await api.post("/api/performers", {
      name: names[key],
      disambiguation: `${key} ${stamp}`,
    });
    expect(
      created.ok,
      `POST /api/performers "${names[key]}" answered ${created.status}: ${created.text} - a 409 here means this host folds performer names by case even with distinct disambiguations, which would make the case-collapse assertion below unreachable rather than merely failing`,
    ).toBe(true);
    ids[key] = created.json.id;
  }
  expect(
    ids.caseFirst < ids.caseSecond,
    `the case-variant performers were created as ${ids.caseFirst} and ${ids.caseSecond} - not ascending, so the collapse below has no predictable survivor`,
  ).toBe(true);

  // The second one shows that the run would have renamed the first.
  const renameSubjects = {};
  for (const key of ["excluded", "control"]) {
    const video = await seedVideo(isolatedHarness);
    const update = await api.put(`/api/videos/${video.id}`, {
      Title: `Qzmig ${key} ${stamp}`,
      TagIds: key === "excluded" ? [ids.tagExclude] : [],
    });
    expect(update.ok, `titling the ${key} video answered ${update.status}: ${update.text}`).toBe(
      true,
    );
    renameSubjects[key] = {
      id: video.id,
      fileId: video.files[0].id,
      originalPath: video.files[0].path,
    };
  }
  expect(
    (await api.get(`/api/videos/${renameSubjects.excluded.id}`)).json.tags?.map((t) => t.id),
    "the excluded video must actually carry the tag, or its staying put below proves nothing",
  ).toContain(ids.tagExclude);

  // Every field stored by name, and three that the conversion does not touch. The panel shows the performers
  // and tags cards only when the template uses those tokens, and a routing card only when its switch is on.
  const legacyBlob = {
    FilenameTemplate: "$title - $performers [$tags]",
    // A key that the options no longer have.
    AllowedRoots: ["/data"],
    PathDestinations: [{ Pattern: "/data/legacy", Dest: "/data/archive", IsRegex: false }],
    EnableAdvancedRouting: true,
    EnableTagDestinations: true,
    Performers: {
      Whitelist: [names.performerKeep, names.caseFirst, names.caseSecond],
      Blacklist: [names.performerBlock],
    },
    Tags: { Whitelist: [names.tagKeep], Blacklist: [] },
    ExcludeTags: [names.tagExclude, vanishedTag],
    TagDestinations: { [names.tagRoute]: "/data/routed" },
  };
  // The route takes one JSON string.
  const seeded = await api.put(
    `/api/extensions/${EXTENSION_ID}/data/options`,
    JSON.stringify(legacyBlob),
  );
  expect(
    seeded.ok,
    `seeding the legacy options blob answered ${seeded.status}: ${seeded.text}`,
  ).toBe(true);

  // The conversion runs only when Cove loads the extension.
  await isolatedHarness.restart();

  // The panel reads the options once, so it must not be opened before the conversion.
  await pollUntil(
    () => storedOptions(api),
    (o) => o !== undefined && Array.isArray(o.Performers?.WhitelistIds),
    {
      timeoutMs: 120_000,
      label: "the initialize-time conversion to rewrite the stored blob to ids",
    },
  );

  const baseUrl = isolatedHarness.baseUrl;
  const settings = new RenamerSettingsPage(page, baseUrl);
  await settings.goto();

  const tagsCard = card(page, "Tags");
  const tagOnlyInclude = field(tagsCard, "Only include");
  await expect(
    tagOnlyInclude.getByRole("button", { name: `Remove ${names.tagKeep}`, exact: true }),
    `the tag whitelist rule stored as the name "${names.tagKeep}" is not on the panel as a chip carrying that name`,
  ).toBeVisible({ timeout: 15_000 });
  await expect(
    tagOnlyInclude.getByRole("button", { name: /^Remove / }),
    "the one stored tag whitelist name must land as exactly one chip",
  ).toHaveCount(1);
  await expect(
    field(tagsCard, "Never include").getByRole("button", { name: /^Remove / }),
    "the empty legacy Blacklist a real install always emitted must convert to an empty id list - not to a chip, and not by stranding the whole conversion on a half it had nothing to resolve",
  ).toHaveCount(0);

  const performersCard = card(page, "Performers");
  const performerOnlyInclude = field(performersCard, "Only include");
  await expect(
    performerOnlyInclude.getByRole("button", {
      name: `Remove ${names.performerKeep}`,
      exact: true,
    }),
    "the performer whitelist rule did not survive as a named chip",
  ).toBeVisible();
  await expect(
    performerOnlyInclude.getByRole("button", { name: `Remove ${names.caseFirst}`, exact: true }),
    "the surviving half of the case-variant pair must be the LOWEST id, whose name is the first-created spelling",
  ).toBeVisible();
  await expect(
    performerOnlyInclude.getByRole("button", { name: `Remove ${names.caseSecond}`, exact: true }),
    "both case variants survived as separate chips - the two stored names resolve to one id, so this rule now covers one performer where it covered two, and that narrowing is what the changelog discloses",
  ).toHaveCount(0);
  await expect(
    performerOnlyInclude.getByRole("button", { name: /^Remove / }),
    "three stored names must land as exactly two chips: the keep performer, plus one survivor of the case-variant pair",
  ).toHaveCount(2);
  await expect(
    field(performersCard, "Never include").getByRole("button", {
      name: `Remove ${names.performerBlock}`,
      exact: true,
    }),
    "the performer blacklist rule did not survive as a named chip - the two groups convert independently, so a whitelist that landed says nothing about a blacklist that did not",
  ).toBeVisible();

  await page.getByRole("button", { name: /^Excludes/ }).click();
  const excludeTagCard = field(page, "Exclude by tag");
  await expect(
    excludeTagCard.getByRole("button", { name: `Remove ${names.tagExclude}`, exact: true }),
    'the exclusion that DID resolve is missing, so nothing below distinguishes "the vanished name was dropped" from "the whole field was emptied"',
  ).toBeVisible({ timeout: 15_000 });
  await expect(
    excludeTagCard.getByRole("button", { name: /^Remove / }),
    "the exclusion list holds more than the one rule that could resolve - a name matching nothing in the library must be dropped, because it could never have matched anything",
  ).toHaveCount(1);
  const excludeText = await excludeTagCard.innerText();
  expect(excludeText, `the dropped name "${vanishedTag}" is still on the panel`).not.toContain(
    vanishedTag,
  );
  expect(
    excludeText,
    "a chip is stuck on the host loading placeholder, which is what an id resolving to no entity looks like - the conversion wrote an id the library does not have",
  ).not.toContain("Loading tag...");

  // A <label> passes a click on to its first control, and in Cove's selector that is a chip's Remove button.
  await expect(
    excludeTagCard,
    "the exclusion field no longer resolves to exactly one block, so everything scoped to it below is being read off some other part of the page",
  ).toHaveCount(1);
  await excludeTagCard.getByText("Exclude by tag", { exact: true }).click();
  await expect(
    excludeTagCard.getByRole("button", { name: /^Remove / }),
    "clicking the field's heading text deleted a configured exclusion - the rule is gone with no message shown and nothing to put it back",
  ).toHaveCount(1);
  await expect(
    excludeTagCard,
    "the field's block carries no accessible name, so the heading a user reads names nothing",
  ).toHaveAccessibleName("Exclude by tag");
  await expect(
    excludeTagCard.getByRole("combobox", { name: "Exclude by tag", exact: true }),
    "the host selector's search input carries no name of its own - a group's name does not reach a control nested inside it, so the field label has to be passed to the input",
  ).toHaveCount(1);

  const tagDestinations = card(page, "Per-tag destinations");
  // `has` must start at the page, because Playwright looks for it inside each candidate. `last` is the row
  // itself.
  const routedRow = tagDestinations
    .locator("div")
    .filter({ has: page.getByRole("button", { name: `Remove ${ids.tagRoute}`, exact: true }) })
    .last();
  await expect(
    routedRow,
    "the committed per-tag destination row is gone - its map key did not survive re-keying from the tag name to that tag's id",
  ).toBeVisible({ timeout: 15_000 });
  await expect(
    routedRow.getByText(names.tagRoute, { exact: true }),
    "the destination row shows its opaque id rather than the tag name the host resolves it to",
  ).toBeVisible();
  await expect(
    routedRow.getByRole("combobox"),
    "the stored path did not become the library path holding it",
  ).toHaveValue("/data");
  await expect(
    routedRow.getByRole("textbox"),
    "the remainder of the stored path did not survive as the folder rendered under that root",
  ).toHaveValue("routed");

  await expect(
    settings.filenameTemplateInput,
    "the filename template changed across a conversion that has no business touching it - this is the field a typed converter would have reset to its default, and the whole reason the conversion works on raw JSON",
  ).toHaveValue(legacyBlob.FilenameTemplate);
  const advancedRouting = card(page, "Source-path destinations");
  await expect(
    advancedRouting.getByRole("textbox", { name: "Source path" }),
    "the stored source-path rule did not survive the conversion",
  ).toHaveValue("/data/legacy");
  await expect(
    advancedRouting.getByRole("combobox", { name: "Under" }),
    "the source-path rule survived but its destination root did not",
  ).toHaveValue("/data");
  await expect(
    advancedRouting.getByRole("textbox", { name: "Folder template" }),
    "the source-path rule's destination root survived but the folder under it did not",
  ).toHaveValue("archive");

  await advancedRouting.getByText("Source path", { exact: true }).click();
  await expect(
    advancedRouting.getByRole("textbox", { name: "Source path" }),
    "clicking a plain field's heading text no longer put the cursor in its input, so the label element was taken off every Field rather than off the entity selectors alone",
  ).toBeFocused();

  const subjectIds = [renameSubjects.excluded.id, renameSubjects.control.id];
  const preview = await api.post(`${ROUTE}/preview`, {
    EntityType: "video",
    EntityIds: subjectIds,
  });
  expect(preview.status, `preview answered ${preview.status}: ${preview.text}`).toBe(200);
  const statusOf = (subject) =>
    preview.json.items.find((item) => item.fileId === subject.fileId)?.status;
  expect(
    statusOf(renameSubjects.excluded),
    "the video carrying the converted exclusion's tag is not planned as excluded",
  ).toBe("skipExcluded");
  expect(
    statusOf(renameSubjects.control),
    "the untagged video would not be renamed either, so the exclusion above decides nothing",
  ).toBe("rename");

  await renameVideos(api, subjectIds);
  await pollUntil(
    () => api.get(`/api/videos/${renameSubjects.control.id}`).then((r) => r.json),
    (v) => v.files[0].path !== renameSubjects.control.originalPath,
    { label: "the untagged video to be renamed" },
  );
  expect(
    (await api.get(`/api/videos/${renameSubjects.excluded.id}`)).json.files[0].path,
    "the excluded video was renamed - the converted exclusion no longer matches its tag",
  ).toBe(renameSubjects.excluded.originalPath);
});
