import { test, expect, pollUntil, storedOptions } from "../lib/renamer-fixtures.mjs";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";

async function createTag(api, name) {
  const created = await api.post("/api/tags", { Name: name });
  expect(created.ok, `creating tag '${name}' failed with ${created.status}`).toBe(true);
  expect(typeof created.json.id, `tag '${name}' came back with no numeric id`).toBe("number");
  return created.json.id;
}

async function tagSelector(page) {
  const toggle = page.getByRole("switch", { name: /Per-tag destinations/i });
  await toggle.waitFor({ state: "visible", timeout: 30_000 });
  if ((await toggle.getAttribute("aria-checked")) !== "true") {
    await toggle.click();
  }

  // Cove's search box has no label here.
  const input = page.getByPlaceholder(/Search tags/i).first();
  await input.waitFor({ state: "visible", timeout: 30_000 });
  return input;
}

test("the host tag selector stores the picked tag's id and renders its name back", async ({
  page,
  baseUrl,
  api,
  restoredOptions: _restoredOptions,
}) => {
  const tagId = await createTag(api, "e2e-routed-tag");

  const settings = new RenamerSettingsPage(page, baseUrl);
  await settings.goto();
  const input = await tagSelector(page);
  await input.fill("e2e-routed-tag");

  const result = page.getByText("e2e-routed-tag", { exact: true }).first();
  await result.waitFor({ state: "visible", timeout: 30_000 });
  await result.click();

  // Every destination on the panel has these two controls, so the search is limited to the add row.
  const addRow = page.getByRole("group", { name: "Add tag rule", exact: true });
  // By name, because the tag search box is a combobox too.
  await addRow.getByRole("combobox", { name: "Under", exact: true }).selectOption("/data");
  await addRow.getByPlaceholder("$studio/$year").fill("routed");
  await page.getByRole("button", { name: /Add tag rule/i }).click();
  await settings.save();

  const saved = await pollUntil(
    () => storedOptions(api),
    (o) => o !== undefined && Object.keys(o.TagDestinations ?? {}).length > 0,
    { label: "a saved tag destination" },
  );
  expect(Object.keys(saved.TagDestinations)).toContain(String(tagId));
  expect(saved.TagDestinations[String(tagId)]).toEqual({ Root: "/data", Template: "routed" });

  await settings.goto();
  await expect(page.getByText("e2e-routed-tag").first()).toBeVisible({ timeout: 30_000 });

  const tagRules = page.getByRole("switch", { name: "Enable Per-tag destinations", exact: true });
  await tagRules.click();
  await settings.save();

  const switchedOff = await storedOptions(api);
  expect(switchedOff.RouteByTag).toBe(false);
  expect(Object.keys(switchedOff.TagDestinations)).toContain(String(tagId));

  await settings.goto();
  await expect(tagRules).toHaveAttribute("aria-checked", "false");
});

test("the host selector offers no way to create a tag from the settings panel", async ({
  page,
  baseUrl,
  api,
}) => {
  // Cove's control offers to create a tag by default. On this page it must not.
  await createTag(api, "e2e-create-probe");

  const settings = new RenamerSettingsPage(page, baseUrl);
  await settings.goto();
  const input = await tagSelector(page);

  // A search that finds something first, so the control is known to work.
  await input.fill("e2e-create-probe");
  await page
    .getByText("e2e-create-probe", { exact: true })
    .first()
    .waitFor({ state: "visible", timeout: 30_000 });

  // Cove shows this text only after the search has ended, and only where it would else offer to create.
  const absent = "e2e-absent-tag-name";
  await input.fill(absent);
  await expect(page.getByText("No tags found").first()).toBeVisible({ timeout: 30_000 });
  await expect(page.getByText(new RegExp(`Create .*${absent}`, "i"))).toHaveCount(0);
});
