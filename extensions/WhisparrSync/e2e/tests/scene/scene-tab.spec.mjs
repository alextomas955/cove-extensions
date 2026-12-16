// The scene tab on a video detail page, in a real containerized host.
//
// The tab states what the instance holds, and its four controls are pressed against a real
// instance.
//
// Nothing below the browser can see the whole path this tab needs. Four strings bind it across two
// repositories: the manifest's page type, its tab key, its component name and the key the bundle
// registers a component under. The host resolves the last pair by exact string and renders nothing,
// with no error anywhere, when they differ. Behind the tab sit the read route, the identity
// resolution off the library's own stored row, the read against the instance and the projection,
// and a break in any one of them shows up as a tab that draws nothing.
//
// What it needs: a Cove container, an installed extension and a real Whisparr instance. No metadata
// credential, because the identifier the scene is named by is the library's own stored row and this
// surface reaches no provider at all.
//
// The asserted state is the instance's own. The seed answers with the entity as the instance
// projects it, and the expected chip label is derived from that answer. A label derived from what
// the seed asked for would agree with itself if the read or the projection dropped the value.
//
// Playwright's --grep matches the concatenated title and never the filename, so the describe title
// below is what selects this file's tests. Every test added here goes inside the same block.
//
// If this spec goes red, read the run log for a container-not-running line before debugging the UI.
// A red end-to-end run in this repository is usually the Cove container dying rather than the page
// under test.
import { randomUUID } from "node:crypto";

import {
  expect,
  searching,
  seedCoveVideo,
  SPEC_BUDGET_MS,
  test,
  whisparrActivity,
} from "../../lib/connected-fixture.mjs";
import { SETTLE_DWELL_MS, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { fileRowsAfter } from "../../lib/reflect-owned-steps.mjs";
import { hostDetailTabs, visit, watchBundleErrors } from "../../lib/steps.mjs";

// The tab's label, transcribed by hand from the manifest that advertises it. A spec importing the
// same constant the manifest declares would be asserting that a string equals itself.
const TAB_LABEL = "Whisparr";

// The two fact labels a long instance-supplied name can reach, transcribed the same way.
const PROFILE_ROW_LABEL = "Quality profile";
const CUTOFF_ROW_LABEL = "Cutoff";

// The two values in the fact block a reader can make any length, and the only two: a quality
// profile's own name, and the name of the quality group a profile's cutoff resolves to. Every other
// value the block can hold comes out of the instance's own quality vocabulary, which is 29 fixed
// names whose longest is 12 characters - a renamed quality DEFINITION does not reach the name the
// scene's row carries, measured against this pinned build.
const LONG_PROFILE_NAME =
  "A quality profile a reader named at length, eighty-four characters all told, no less";
const LONG_CUTOFF_GROUP_NAME =
  "A quality group a reader named at length, eighty-three characters all told, no less";

// The same two names before a reader lengthens them, short enough to fit their box at the narrowest
// width. The block is measured with these first, on the same scene, so the only thing that differs
// between the two readings is what the instance answers.
const SHORT_PROFILE_NAME = "Short";
const SHORT_CUTOFF_GROUP_NAME = "Small";

// What makes a name long enough to overflow its box. The overflow itself is measured on the page,
// where the long names are read as wider than the box they sit in. The Quality row's own names are
// held under this length, so that row never carries a name this measurement did not drive.
const LONG_NAME_FLOOR = 80;

// The two widths the fact block is measured at: the default the rest of this suite drives, and the
// narrowest a reader is offered.
const WIDE_VIEWPORT = { width: 1280, height: 900 };
const NARROW_VIEWPORT = { width: 360, height: 740 };

// The labels a scene's state can read as, transcribed from the shipped vocabulary.
const MONITORED = "Monitored";
const UNMONITORED = "Unmonitored";
const NOT_ADDED = "Not added";

// What the tab states when the instance turned a press down, transcribed the same way.
const INSTANCE_REFUSED = "Whisparr would not do this. Nothing here was changed.";
const EXCLUDED = "Excluded";
const STATUS_UNKNOWN = "Unknown";

// The control names and the one confirmation sentence, transcribed by hand from the shipped copy. A
// spec importing the constants would be asserting that a string equals itself.
const ADD = "Add to Whisparr";
const MONITOR = "Monitor in Whisparr";
const UNMONITOR = "Unmonitor in Whisparr";
const SEARCH = "Search now";
const EXCLUDE = "Exclude from Whisparr";
const REMOVE_EXCLUSION = "Remove exclusion";
const SEARCH_IS_WITH_WHISPARR = "Whisparr is searching for this scene.";
const LINK_MY_FILE = "Link my file";
const FILE_NOT_IN_WHISPARR =
  "Whisparr lists this scene as missing, but Cove has its file. Whisparr downloads a missing scene it monitors when your indexers offer it. Link my file gives Whisparr the file Cove has.";
const LINK_RESULT = "1 given a folder of their own, 1 linked, 1 recorded by Whisparr, 0 refused.";

// Each budget names the operation it bounds, so a failure says which one blew it rather than
// reporting the whole test as a timeout naming nothing.
const TAB_BUDGET_MS = 30_000;
const REGION_BUDGET_MS = 90_000;
const LINK_RUN_BUDGET_MS = 60_000;
const REREAD_BUDGET_MS = 30_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

/** The tab, by the only name the host draws it under. */
const whisparrTab = (page) => page.getByRole("tab", { name: TAB_LABEL, exact: true }).first();

/**
 * Seeds one scene on both sides and answers with the Cove video and the state the INSTANCE reports.
 *
 * The instance's entry is written into its own datastore rather than added through its API: an add
 * resolves the identifier against the vendor's metadata service, so a scene's mere existence would
 * depend on someone else's uptime. The seed reads the row back through the instance's own API, and
 * the expected label is derived from that read.
 */
async function seedScene(coveApi, whisparr, { label, monitored, qualityProfileId }) {
  const remoteId = randomUUID();

  const onInstance = await whisparr.seedEntity({
    kind: "scene",
    foreignId: remoteId,
    title: `Whisparr ${label}`,
    monitored,
    ...(qualityProfileId === undefined ? {} : { qualityProfileId }),
  });

  const title = `${label} ${remoteId.slice(0, 8)}`;
  const video = await seedCoveVideo(coveApi, {
    title,
    remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
  });

  expect(
    typeof onInstance.monitored,
    `the instance projected the seeded scene "${remoteId}" without a monitored flag, so there is no state to compare the tab against`,
  ).toBe("boolean");

  return { ...video, title, remoteId, statedAs: onInstance.monitored ? MONITORED : UNMONITORED };
}

/**
 * The state label the INSTANCE's own answer puts this scene in, read off the instance every time.
 *
 * Exclusion is read first, matching the shipped vocabulary's own order: a scene that is both
 * excluded and held reads as excluded. Nothing here is derived from what a press asked for, so a
 * tab that painted an optimistic state disagrees with this rather than agreeing with itself.
 */
async function stateOnInstance(api, remoteId) {
  const exclusions = await api.get("/api/v5/exclusions");
  const rows = Array.isArray(exclusions.json) ? exclusions.json : [];
  if (rows.some((row) => row.foreignId === remoteId)) return EXCLUDED;

  const held = await api.get(`/api/v5/movie?stashId=${encodeURIComponent(remoteId)}`);
  const row = Array.isArray(held.json) ? held.json[0] : held.json;
  if (row === undefined || row === null) return NOT_ADDED;
  return typeof row.monitored === "boolean"
    ? row.monitored
      ? MONITORED
      : UNMONITORED
    : STATUS_UNKNOWN;
}

/**
 * One control, found by the accessible name it announces.
 *
 * Anchored at the start rather than matched exactly: a disabled control announces its own name and
 * then its reason, and a reason-only match would pass a control whose name was lost.
 */
const sceneControl = (page, label) => page.getByRole("button", { name: new RegExp(`^${label}`) });

/**
 * The tab's own fact block, found by a label every scene the geometry is read on carries.
 *
 * Scoped rather than page-wide: the host draws lists of its own on a video page, and a bare shape
 * locator would find one of those on a tab that drew nothing.
 */
const sceneFacts = (page) =>
  page.locator("dl").filter({ has: page.getByText(PROFILE_ROW_LABEL, { exact: true }) });

/**
 * The tab's own header row, found by the mark it draws on the left.
 *
 * The innermost such row: a host ancestor laid out the same way would otherwise match too, and the
 * chip locator below would then reach a host pill elsewhere on the video page.
 */
const sceneHeader = (page) =>
  page
    .locator("div.justify-between")
    .filter({ has: page.locator('svg[aria-label="Whisparr"]') })
    .last();

/**
 * The state chip, located by its shape and asserted on by its words.
 *
 * The chip's label shares its element with a drawn mark, so the element carries both and an
 * exact-text locator finds nothing. Same reason library-status.spec.mjs locates its card badges
 * this way.
 */
const stateChip = (page) => sceneHeader(page).locator("span.rounded-full");

/** Waits until the tab's own chip reads the state the instance answered, and answers with it. */
async function chipAgreesWithInstance(page, api, remoteId, what) {
  const stated = await stateOnInstance(api, remoteId);
  await expect(
    stateChip(page),
    `${what}: the instance answers "${stated}" for this scene and the tab does not read it, so the tab is painting a state of its own rather than reading one back`,
  ).toHaveText(new RegExp(`${stated}$`), { timeout: REGION_BUDGET_MS });
  return stated;
}

/**
 * A quality profile body carrying the two names a caller decides, composed off a profile the
 * instance itself holds.
 *
 * Composed rather than written out: the profile resource carries a 25-item quality list and a
 * format-item list, and a hand-written body is a transcription of the instance's schema that goes
 * stale under it. Only the two names and the cutoff are this test's.
 *
 * The cutoff is pointed at a GROUP because a group's name is the reader's own. A cutoff resolving to
 * a single quality reads that quality's name out of the instance's fixed vocabulary, which no reader
 * can lengthen.
 */
function profileNamed(template, profileName, groupName) {
  const group = (template.items ?? []).find(
    (item) => Array.isArray(item.items) && item.items.length > 0,
  );
  expect(
    group,
    "the instance's own profile declares no quality group, so there is no name a reader could have made long",
  ).toBeDefined();
  return {
    ...template,
    name: profileName,
    cutoff: group.id,
    items: template.items.map((item) =>
      item.id === group.id ? { ...item, name: groupName, allowed: true } : item,
    ),
  };
}

/**
 * Reads the two names back off the instance.
 *
 * The write's own answer is not the evidence. The names are what the tab is measured against, and a
 * name the instance shortened would make the measurement agree with itself.
 */
async function expectProfileNames(api, id, profileName, groupName) {
  const held = await api.get(`/api/v5/qualityprofile/${String(id)}`);
  expect(held.json?.name, "the instance holds a profile name other than the one it was sent").toBe(
    profileName,
  );
  const cutoffItem = (held.json?.items ?? []).find((item) => item.id === held.json.cutoff);
  expect(
    cutoffItem?.name,
    "the instance's cutoff does not resolve to the named group, so the Cutoff row has no such value to render",
  ).toBe(groupName);
}

/** Puts a quality profile carrying the two names on the instance, and answers with its id. */
async function seedProfile(api, { profileName, groupName }) {
  const profiles = await api.get("/api/v5/qualityprofile");
  expect(
    profiles.status,
    `GET the instance's quality profiles answered ${String(profiles.status)}`,
  ).toBe(200);
  const template = Array.isArray(profiles.json) ? profiles.json[0] : undefined;
  expect(
    template,
    "the instance offers no quality profile to compose one from, so there is nothing to seed",
  ).toBeDefined();

  const body = profileNamed(template, profileName, groupName);
  delete body.id;
  const made = await api.post("/api/v5/qualityprofile", body);
  expect(
    made.status,
    `the instance refused a quality profile named "${profileName}": ${String(made.status)} ${made.text.slice(0, 300)}`,
  ).toBe(201);
  await expectProfileNames(api, made.json.id, profileName, groupName);
  return made.json.id;
}

/** Renames a profile the instance holds, and the group its cutoff resolves to. */
async function renameProfile(api, id, { profileName, groupName }) {
  const held = await api.get(`/api/v5/qualityprofile/${String(id)}`);
  expect(held.status, `GET the profile to rename answered ${String(held.status)}`).toBe(200);
  const answered = await api.put(
    `/api/v5/qualityprofile/${String(id)}`,
    profileNamed(held.json, profileName, groupName),
  );
  expect(
    answered.status,
    `the instance refused a ${String(profileName.length)}-character profile name: ${String(answered.status)} ${answered.text.slice(0, 300)}`,
  ).toBeLessThan(300);
  await expectProfileNames(api, id, profileName, groupName);
}

/**
 * The rendered geometry of the fact block, read off the elements the host laid out.
 *
 * Runs in the page because none of it is in the DOM: a value that truncates is one whose text is
 * wider than its own box, which is a pair of layout reads, and a class name cannot report either.
 */
const FACT_BLOCK_GEOMETRY = (dl) => {
  const box = (el) => {
    const rect = el.getBoundingClientRect();
    return {
      x: Math.round(rect.x),
      right: Math.round(rect.right),
      width: Math.round(rect.width),
      height: Math.round(rect.height),
    };
  };
  // The host's own content column. The block is laid out inside it, so it is what a block that grew
  // would have to grow past.
  const column = dl.closest("section");
  return {
    block: box(dl),
    blockOverflow: { scrollWidth: dl.scrollWidth, clientWidth: dl.clientWidth },
    column: column === null ? null : box(column),
    rows: Array.from(dl.children).map((row) => {
      const dt = row.querySelector("dt");
      const dd = row.querySelector("dd");
      return {
        label: dt === null ? null : dt.textContent.trim(),
        labelX: dt === null ? null : Math.round(dt.getBoundingClientRect().x),
        value: dd === null ? null : dd.textContent.trim(),
        title: dd === null ? null : dd.getAttribute("title"),
        valueScrollWidth: dd === null ? null : dd.scrollWidth,
        valueClientWidth: dd === null ? null : dd.clientWidth,
        height: box(row).height,
      };
    }),
  };
};

/**
 * Measures the open tab's fact block at `viewport`.
 *
 * The tab is re-opened when the resize left it closed: which tab strip a detail page draws follows
 * its viewport, so a resize can re-mount the strip.
 */
async function factBlockAt(page, viewport, what) {
  await page.setViewportSize(viewport);
  await expect(whisparrTab(page), `${what}: no ${TAB_LABEL} tab at this width`).toBeVisible({
    timeout: TAB_BUDGET_MS,
  });
  if ((await sceneFacts(page).count()) === 0) await whisparrTab(page).click();
  await expect(
    sceneFacts(page).first(),
    `${what}: the tab drew no fact block, so there is no layout to measure`,
  ).toBeVisible({ timeout: REGION_BUDGET_MS });
  // The host animates its sidebar's width when the viewport crosses its breakpoint.
  await page.evaluate(() =>
    Promise.allSettled(
      document
        .getAnimations()
        .filter((animation) => animation instanceof CSSTransition)
        .map((transition) => transition.finished),
    ),
  );
  return sceneFacts(page).first().evaluate(FACT_BLOCK_GEOMETRY);
}

/** The row a label names, in a geometry reading. */
const factRow = (geometry, label) => geometry.rows.find((row) => row.label === label);

/**
 * Asserts that the two long values truncate inside the block instead of widening it.
 *
 * `short` is the same block at the same width with the values the instance's own defaults produce,
 * measured in the same run rather than read from a record of an earlier one.
 */
function expectLongNamesTruncate(long, short, at) {
  for (const [label, named] of [
    [PROFILE_ROW_LABEL, LONG_PROFILE_NAME],
    [CUTOFF_ROW_LABEL, LONG_CUTOFF_GROUP_NAME],
  ]) {
    const row = factRow(long, label);
    expect(row, `${at}: the block draws no ${label} row`).toBeDefined();
    expect(
      row.value,
      `${at}: the ${label} row reads "${String(row.value)}" and not the long name the instance holds, so nothing long was rendered here`,
    ).toBe(named);
    expect(
      row.title,
      `${at}: the ${label} row truncates and carries "${String(row.title)}" on the element, so a reader cannot recover the whole name`,
    ).toBe(named);
    expect(
      row.valueScrollWidth,
      `${at}: the ${label} value is ${String(row.valueScrollWidth)}px of text in a ${String(row.valueClientWidth)}px box, so it is not overflowing and nothing here measures truncation`,
    ).toBeGreaterThan(row.valueClientWidth);
    expect(
      row.height,
      `${at}: the ${label} row is ${String(row.height)}px tall against ${String(factRow(short, label).height)}px with a short value, so the long name wrapped rather than truncating`,
    ).toBe(factRow(short, label).height);
  }

  expect(long.column, `${at}: the block sits in no host content column`).not.toBeNull();
  expect(
    long.column.right,
    `${at}: the host's content column ends at ${String(long.column.right)} with a long name and at ${String(short.column.right)} with a short one, so the value the instance answered moved the host's own layout`,
  ).toBe(short.column.right);
  expect(
    long.block.right,
    `${at}: the fact block ends at ${String(long.block.right)} and the host's content column ends at ${String(long.column.right)}, so a long name pushed the block past the column`,
  ).toBeLessThanOrEqual(long.column.right);
  expect(
    long.block.right,
    `${at}: the fact block ends at ${String(long.block.right)} with a long name and at ${String(short.block.right)} with a short one, so its width follows what the instance answered`,
  ).toBe(short.block.right);
  expect(
    long.blockOverflow.scrollWidth,
    `${at}: the block holds ${String(long.blockOverflow.scrollWidth)}px of content in ${String(long.blockOverflow.clientWidth)}px, so it overflows itself`,
  ).toBe(long.blockOverflow.clientWidth);

  const labelColumns = [...new Set(long.rows.map((row) => row.labelX))];
  expect(
    labelColumns,
    `${at}: the ${String(long.rows.length)} labels sit at ${labelColumns.join(", ")}, so one of them is out of alignment with the rest`,
  ).toHaveLength(1);
  expect(
    long.rows.map((row) => row.labelX),
    `${at}: the labels moved from where the short values left them`,
  ).toEqual(short.rows.map((row) => row.labelX));
}

/**
 * Asserts that the two short values fit their boxes, which is what makes them a baseline.
 *
 * A short value that already truncated would give the long reading nothing to be compared against.
 */
function expectShortNamesFit(short, at) {
  for (const label of [PROFILE_ROW_LABEL, CUTOFF_ROW_LABEL]) {
    const row = factRow(short, label);
    expect(row, `${at}: the block draws no ${label} row`).toBeDefined();
    expect(
      row.valueScrollWidth,
      `${at}: the short ${label} value already overflows its own box, so it is no baseline for a long one`,
    ).toBe(row.valueClientWidth);
  }
}

/**
 * Opens the tab on `path` and measures its fact block at both widths.
 *
 * `expected` is text the instance answered, waited for before anything is measured, so the geometry
 * is read off a completed read rather than off whatever a row held while one was in flight.
 */
async function factBlockOnPage(page, baseUrl, path, expected, what) {
  await page.setViewportSize(NARROW_VIEWPORT);
  await visit(page, baseUrl, path, hostDetailTabs(page), what);
  await expect(whisparrTab(page), `${what}: the page drew no ${TAB_LABEL} tab`).toBeVisible({
    timeout: TAB_BUDGET_MS,
  });
  await whisparrTab(page).click();
  await expect(
    sceneFacts(page).first(),
    `${what}: the tab never drew "${expected}", which is what the instance holds for this scene`,
  ).toContainText(expected, { timeout: REGION_BUDGET_MS });

  return {
    narrow: await factBlockAt(page, NARROW_VIEWPORT, `${what} at 360`),
    wide: await factBlockAt(page, WIDE_VIEWPORT, `${what} at 1280`),
  };
}

/**
 * One scene's whole movie resource, as the instance holds it.
 */
async function sceneResource(api, remoteId, what) {
  const held = await api.get(`/api/v5/movie?stashId=${encodeURIComponent(remoteId)}`);
  expect(held.status, `${what}: the instance answered ${String(held.status)}`).toBe(200);
  const row = Array.isArray(held.json) ? held.json[0] : held.json;
  expect(row, `${what}: the instance holds no row for this scene`).toBeDefined();
  return row;
}

/**
 * Every member path at which two resources differ, walked whole and to the leaves.
 *
 * A whole-object walk rather than a list of the fields someone thought to name: the field a request
 * carries away unnoticed is exactly the one no list has on it.
 */
function differingPaths(before, after, path = "") {
  const shape = (value) =>
    value === null ? "null" : Array.isArray(value) ? "array" : typeof value;
  const here = path === "" ? "the whole resource" : path;
  if (shape(before) !== shape(after)) return [here];
  if (shape(before) === "object" || shape(before) === "array") {
    const members = [...new Set([...Object.keys(before), ...Object.keys(after)])];
    return members.flatMap((member) =>
      differingPaths(before[member], after[member], path === "" ? member : `${path}.${member}`),
    );
  }
  return before === after ? [] : [here];
}

/**
 * Keeps the instance busy with another file until the answered function is called.
 *
 * The instance runs one command that needs the disk at a time, so an import queued behind this scan
 * waits for it. The file scanned is a named pipe, and opening one blocks until something writes to
 * it. The pipe is named for a scene of its own, because the scan opens only a file it can match.
 */
async function occupyDiskQueue(whisparr) {
  const title = "Harbour";
  await whisparr.seedEntity({ kind: "scene", foreignId: randomUUID(), title });

  const pipe = `/tmp/${title}.mp4`;
  const run = async (line) => {
    const ran = await whisparr.container.exec(["sh", "-c", line], { user: "root" });
    expect(ran.exitCode, `\`${line}\` failed in the instance: ${ran.output}`).toBe(0);
  };
  await run(`mkfifo -m 666 '${pipe}'`);
  const scan = await whisparr.api.post("/api/v5/command", {
    name: "DownloadedMoviesScan",
    path: pipe,
  });
  expect(scan.status, `the instance took no scan: ${scan.text}`).toBe(201);

  // Moved before it is opened, so the scan finds no file to go on with and ends.
  return () => run(`mv '${pipe}' '${pipe}.done' && : <> '${pipe}.done'`);
}

test.describe("scene tab", () => {
  test("states the state Whisparr holds for the scene", async ({ page, baseUrl, connected }) => {
    const { api: coveApi, whisparr } = connected;

    const bundleErrors = watchBundleErrors(page);

    const scene = await seedScene(coveApi, whisparr, { label: "Held", monitored: true });

    await visit(
      page,
      baseUrl,
      `/video/${String(scene.id)}`,
      hostDetailTabs(page),
      "the video detail page",
    );

    // The host wires its own tab list per page type and adds the extension tabs the manifest
    // declares, so an absent tab here is this extension's registration rather than the host's
    // reach.
    await expect(
      whisparrTab(page),
      `the video detail page: the host drew its own detail tabs and no ${TAB_LABEL} tab, so this extension's tab registration did not reach the manifest the host served.`,
    ).toBeVisible({ timeout: TAB_BUDGET_MS });

    await whisparrTab(page).click();

    await expect(
      sceneHeader(page),
      "the tab mounted and drew no header. A blank region is what a wrong component-map key looks like: it resolves to nothing, renders nothing and reports nothing.",
    ).toBeVisible({ timeout: REGION_BUDGET_MS });

    await expect(
      stateChip(page),
      `the tab drew no state chip reading "${scene.statedAs}", which is what the instance itself answered for the seeded scene`,
    ).toHaveText(new RegExp(`${scene.statedAs}$`), { timeout: REGION_BUDGET_MS });

    // A LONG NAME THE INSTANCE SUPPLIED, IN THE SAME CONTAINER. Its own test would need a second
    // Cove, a second install, a second browser and a second Whisparr for one page read, which is
    // the cost the five-case test below is batched to avoid.
    //
    // MEASURED, NOT INSPECTED. The value element carries `truncate` and a `title`, and neither
    // says whether the text overflows its own box or whether the block grew to fit it. Both are
    // layout reads: text wider than its box, and a block no wider than the column it sits in and
    // no wider than the same block with a short value.
    // One scene, read twice. The profile is renamed between the two readings rather than a second
    // scene being seeded under a second profile: the width of the host's content column follows
    // the page it is on, so two pages cannot tell a block widened by a value from a block sitting
    // in a wider column. Same video, same tab, same two viewports, and the instance's answer is
    // the only thing that differs.
    const instance = whisparr.api;
    const profileId = await seedProfile(instance, {
      profileName: SHORT_PROFILE_NAME,
      groupName: SHORT_CUTOFF_GROUP_NAME,
    });
    const measured = await seedScene(coveApi, whisparr, {
      label: "Named",
      monitored: true,
      qualityProfileId: profileId,
    });
    const measuredPath = `/video/${String(measured.id)}`;

    const short = await factBlockOnPage(
      page,
      baseUrl,
      measuredPath,
      SHORT_PROFILE_NAME,
      "the fact block with the short names",
    );
    expectShortNamesFit(short.wide, "at 1280");
    expectShortNamesFit(short.narrow, "at 360");

    await renameProfile(instance, profileId, {
      profileName: LONG_PROFILE_NAME,
      groupName: LONG_CUTOFF_GROUP_NAME,
    });
    const long = await factBlockOnPage(
      page,
      baseUrl,
      measuredPath,
      LONG_PROFILE_NAME,
      "the fact block with the long names",
    );

    expectLongNamesTruncate(long.wide, short.wide, "at 1280");
    expectLongNamesTruncate(long.narrow, short.narrow, "at 360");

    // The Quality row's own value is out of a reader's reach: it is the name of the file's
    // quality, and the instance's quality vocabulary is fixed. Asserted so a build that made it
    // unbounded is not left measured by a value that no longer bounds it.
    const vocabulary = await instance.get("/api/v5/qualitydefinition");
    const longestQualityName = (vocabulary.json ?? [])
      .map((definition) => definition.quality?.name ?? "")
      .reduce((longest, name) => (name.length > longest.length ? name : longest), "");
    expect(
      longestQualityName.length,
      `the instance's longest quality name is now "${longestQualityName}" at ${String(longestQualityName.length)} characters, so the Quality row can carry a name this measurement never drove through it`,
    ).toBeLessThan(LONG_NAME_FLOOR);

    // Does NOT depend on the tab rendering: a bundle that failed to load is reported to the console
    // whether or not anything drew.
    bundleErrors.assertNone("the video detail page");
  });

  // FIVE CASES IN ONE TEST, and the reason is cost rather than convenience. Each case needs a Cove
  // container, an extension install, a browser and a real Whisparr, and the verbs act on the same
  // scene in an order that matters: exclude changes the state monitor and search read back, so it
  // goes last. This is the shape missing-card.spec.mjs already uses for the same reason.
  //
  // Every state assertion is the instance's own. No case supplies the state it then asserts: after
  // each press the instance is read and the tab is asserted to agree with what it answered. A tab
  // painting the state the browser asked for disagrees with that read whenever a verb is refused,
  // which is the failure this spec exists to catch.
  test("controls: add, monitor, search now and exclude, driven against the instance", async ({
    page,
    baseUrl,
    connected,
  }) => {
    const { api: coveApi, whisparr } = connected;

    // Registered before the first press. No control on this tab asks for confirmation, so a dialog
    // opening at all is the failure; dismissing it keeps the run from hanging on the way to saying
    // so.
    const dialogs = [];
    page.on("dialog", async (dialog) => {
      dialogs.push(dialog.type());
      await dialog.dismiss();
    });

    const instance = whisparr.api;

    // CASE 1. Add, on a scene the instance holds no entry for. The Cove video carries an identity
    // row and the instance carries nothing for it, which is the only state the add control is
    // offered in.
    const absentRemoteId = randomUUID();
    const absent = await seedCoveVideo(coveApi, {
      title: `Absent ${absentRemoteId.slice(0, 8)}`,
      remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: absentRemoteId }],
    });

    await visit(
      page,
      baseUrl,
      `/video/${String(absent.id)}`,
      hostDetailTabs(page),
      "the video detail page for a scene the instance does not hold",
    );
    await expect(whisparrTab(page)).toBeVisible({ timeout: TAB_BUDGET_MS });
    await whisparrTab(page).click();
    await expect(sceneHeader(page)).toBeVisible({
      timeout: REGION_BUDGET_MS,
    });

    // The three controls this state stops each announce their own name first and their reason
    // after it. A control whose name was lost still carries its reason, so the reason alone
    // proves nothing.
    for (const label of [MONITOR, SEARCH]) {
      await expect(
        sceneControl(page, label),
        `${label} is unavailable on a scene the instance does not hold and did not announce itself by name`,
      ).toBeDisabled();
    }
    await expect(sceneControl(page, ADD)).toBeEnabled();

    // An enabled control announces its own name and nothing after it, so an exact match finds
    // it. A control carrying a reason it is not disabled for would fail this and pass the
    // anchored match above.
    for (const label of [ADD, EXCLUDE]) {
      await expect(
        page.getByRole("button", { name: label, exact: true }),
        `${label} is available and announces something beyond its own name`,
      ).toBeEnabled();
    }

    await sceneControl(page, ADD).click();

    // The instance's answer to the press, which the chip alone cannot report. The instance resolves
    // an add's identifier against its own metadata service before it will create a row, and no
    // stand-in for that service is wired here, so the add is refused and the chip stays as it was.
    // Without this line a press that reached nothing at all agrees with the chip and passes.
    await expect(
      page.getByText(INSTANCE_REFUSED, { exact: false }),
      "the press produced no answer from the instance, so nothing is known to have reached it",
    ).toBeVisible({ timeout: REGION_BUDGET_MS });
    await chipAgreesWithInstance(page, instance, absentRemoteId, "after Add");

    // CASE 2. Monitor, on a scene the instance holds and is not monitoring. The instance's answer
    // before the press is recorded, so the assertion is that the press moved it rather than that
    // it landed on a value this test named.
    const held = await seedScene(coveApi, whisparr, { label: "Held", monitored: false });
    await visit(
      page,
      baseUrl,
      `/video/${String(held.id)}`,
      hostDetailTabs(page),
      "the video detail page for a scene the instance holds",
    );
    await expect(whisparrTab(page)).toBeVisible({ timeout: TAB_BUDGET_MS });
    await whisparrTab(page).click();
    await chipAgreesWithInstance(page, instance, held.remoteId, "before Monitor");

    const beforeMonitor = await stateOnInstance(instance, held.remoteId);
    // The whole resource, not the flag. The composed body carries one member and a unit test pins
    // that; what the instance does with the members the body leaves out is a fact about the
    // instance, and only a read of everything it holds before and after can report it.
    const resourceBefore = await sceneResource(instance, held.remoteId, "before Monitor");
    await sceneControl(page, MONITOR).click();
    await expect(sceneControl(page, UNMONITOR)).toBeVisible({
      timeout: REGION_BUDGET_MS,
    });
    const afterMonitor = await chipAgreesWithInstance(
      page,
      instance,
      held.remoteId,
      "after Monitor",
    );
    expect(
      afterMonitor,
      "the instance answers the same state before and after the press, so nothing reached it",
    ).not.toBe(beforeMonitor);

    const resourceAfter = await sceneResource(instance, held.remoteId, "after Monitor");
    const moved = differingPaths(resourceBefore, resourceAfter);
    expect(
      moved,
      `the press moved ${moved.join(", ")} on the instance. Setting the monitored flag is meant to leave every other field the instance holds exactly as it was.`,
    ).toEqual(["monitored"]);

    // CASE 3. Search now, on the monitored scene. The tab is asserted to state that the instance
    // holds the command, and nothing about a file, a queue or a download: confirming receipt is
    // all the read behind that sentence establishes.
    await sceneControl(page, SEARCH).click();
    await expect(
      page.getByText(SEARCH_IS_WITH_WHISPARR, { exact: false }),
      "the tab said nothing after a search, so a reader has no way to know the instance took it",
    ).toBeVisible({ timeout: REGION_BUDGET_MS });

    const activity = await whisparrActivity(instance);
    expect(
      searching(activity.commandNames).length > 0,
      `the instance's own command roster names no search after the press: ${activity.commandNames.join(", ")}`,
    ).toBe(true);

    // CASE 4. Exclude, and CASE 5, its return leg. One control with two labels, so a reader who
    // excludes the wrong scene fixes it where they broke it.
    await sceneControl(page, EXCLUDE).click();
    await expect(
      sceneControl(page, REMOVE_EXCLUSION),
      "the exclusion control kept its adding label, so the tab offers no way back from the press",
    ).toBeVisible({ timeout: REGION_BUDGET_MS });
    const afterExclude = await chipAgreesWithInstance(
      page,
      instance,
      held.remoteId,
      "after Exclude",
    );
    expect(afterExclude).not.toBe(afterMonitor);

    await sceneControl(page, REMOVE_EXCLUSION).click();
    await expect(
      sceneControl(page, EXCLUDE),
      "the control did not return to its adding label, so the toggle only goes one way",
    ).toBeVisible({ timeout: REGION_BUDGET_MS });
    const afterReturn = await chipAgreesWithInstance(
      page,
      instance,
      held.remoteId,
      "after Remove exclusion",
    );
    expect(afterReturn, "removing the exclusion left the scene reading as excluded").not.toBe(
      afterExclude,
    );

    // Watched for as long as an absence is watched for anywhere here: a dialog that has not been
    // raised yet is indistinguishable from one that never will be.
    await page.waitForTimeout(SETTLE_DWELL_MS);
    expect(
      dialogs,
      `a native browser dialog opened during a press: ${dialogs.join(", ")}. No control on this tab asks for confirmation.`,
    ).toEqual([]);
  });

  test.describe("for a scene whose file only Cove has", () => {
    test.use({ ownedMedia: true });

    test("the missing-file warning clears after Link my file, with no reload", async ({
      page,
      baseUrl,
      connected,
    }) => {
      const { instance, owned, whisparr } = connected;
      const releaseDiskQueue = await occupyDiskQueue(whisparr);

      await visit(
        page,
        baseUrl,
        `/video/${String(owned.video.id)}`,
        hostDetailTabs(page),
        "the video detail page for a scene whose file Whisparr lacks",
      );
      await whisparrTab(page).click();

      const warning = page.getByText(FILE_NOT_IN_WHISPARR, { exact: true });
      await expect(
        warning,
        "the tab does not warn about a scene the instance holds with no file",
      ).toBeVisible({ timeout: REGION_BUDGET_MS });

      const readAfterRun = page.waitForResponse((response) =>
        new URL(response.url()).pathname.endsWith(`/scene/${String(owned.video.id)}`),
      );
      await sceneControl(page, LINK_MY_FILE).click();
      const result = page.getByText(LINK_RESULT, { exact: true });
      await expect(result, "the run did not report that it linked the one file").toBeVisible({
        timeout: LINK_RUN_BUDGET_MS,
      });

      // The run queues the import and ends without waiting for it. The instance has imported nothing
      // when the tab reads the scene at the end of the run, so only a later read can find the file.
      await readAfterRun;
      await expect(
        warning,
        "the warning cleared while the instance's import was still waiting",
      ).toBeVisible();

      await releaseDiskQueue();
      const imported = await fileRowsAfter(instance, owned.entryId);
      expect(
        imported.settled,
        `the instance never imported the file; its file rows last read ${imported.note}`,
      ).toBe(true);
      await expect(
        warning,
        "the instance holds the file and the tab still warns that it has none",
      ).toHaveCount(0, { timeout: REREAD_BUDGET_MS });
      await expect(sceneControl(page, LINK_MY_FILE)).toHaveCount(0);

      // The line belongs to the press, so a page that reloaded would have lost it.
      await expect(result, "the run's result line went away with the warning").toBeVisible();
    });
  });
});
