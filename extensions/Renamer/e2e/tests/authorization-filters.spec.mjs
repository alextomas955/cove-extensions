// Needs Cove's sign-in turned on, and that setting is for a whole Cove, so this file has its own. Cove adds
// its permission filters only on PostgreSQL, so no C# test can cover them.
import { createApiClient } from "@cove-extensions/e2e";
import { loginThroughUi } from "@cove-extensions/e2e/visit";
import { test as base, expect, seedVideo, ROUTE } from "../lib/renamer-fixtures.mjs";
import { followJob } from "../lib/job-steps.mjs";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";
import { readFileSync } from "node:fs";
import path from "node:path";

const WIRE_DOCUMENT = JSON.parse(
  readFileSync(path.join(import.meta.dirname, "..", "..", "wire", "openapi.json"), "utf8"),
);

// More than none, so an empty result for the restricted user means something.
const SEEDED_VIDEOS = 3;

const RESTRICTED_PERMISSIONS = ["videos.write", "files.read"];

const ACCESS_COOKIE = "cove_access_token";
// Cove adds its port to the name.
const ACCESS_COOKIE_NAME = new RegExp(`^${ACCESS_COOKIE}(_\\d+)?$`);

const test = base.extend({
  // Once for the worker. A failed test starts a new worker, so a retry gets a new Cove.
  authz: [
    async ({ harness }, use) => {
      const videoIds = [];
      const fileIds = [];
      for (let i = 0; i < SEEDED_VIDEOS; i++) {
        const video = await seedVideo(harness);
        videoIds.push(video.id);
        fileIds.push(video.files[0].id);
      }

      const restricted = await harness.createRestrictedUser({
        permissions: RESTRICTED_PERMISSIONS,
        denyReadEntityKinds: ["video"],
      });

      await use({
        videoIds,
        fileIds,
        restricted: createApiClient(() => harness.baseUrl, restricted.token),
      });
    },
    { scope: "worker" },
  ],
});

test.use({ coveEnv: { COVE_E2E_AUTH_ENABLED: "true" } });

test.describe.configure({ mode: "default" });

async function readVideoTotal(api, who) {
  const res = await api.get(`/api/videos?perPage=${SEEDED_VIDEOS * 10}`);
  expect(res.status, `GET /api/videos as ${who} answered ${res.status}: ${res.text}`).toBe(200);
  expect(
    typeof res.json?.totalCount,
    `GET /api/videos as ${who} carried no numeric totalCount: ${res.text}`,
  ).toBe("number");
  return res.json.totalCount;
}

test("a preview driven as a restricted principal plans none of the videos its role cannot read", async ({
  api,
  authz,
}) => {
  const { restricted, videoIds, fileIds } = authz;

  // The filters must apply to this user, or the test passes while Cove filters nothing.
  const me = await restricted.get("/api/auth/me");
  expect(me.status, `GET /api/auth/me as the restricted user answered ${me.status}`).toBe(200);
  const permissions = me.json?.permissions;
  expect(Array.isArray(permissions), `/api/auth/me carried no permissions array: ${me.text}`).toBe(
    true,
  );
  expect(
    permissions,
    "the restricted principal holds the wildcard permission, which bypasses every query filter - nothing below would prove anything",
  ).not.toContain("*");

  // Held, so the empty result below comes from the filters and not from a refusal.
  expect(
    permissions,
    "the restricted principal does not hold videos.read, so an empty video read would be a permission refusal rather than a filter decision",
  ).toContain("videos.read");

  expect(
    me.json?.readGrantedEntityKinds ?? [],
    "the restricted role carries a read grant for videos, so the deny rule is not the only thing deciding",
  ).not.toContain("video");

  const ownerTotal = await readVideoTotal(api, "the owner");
  const restrictedTotal = await readVideoTotal(restricted, "the restricted user");

  expect(
    ownerTotal,
    "the owner sees no videos, so the library is empty and a restricted count of zero would prove nothing",
  ).toBeGreaterThan(0);
  expect(
    restrictedTotal,
    "the restricted principal can read video rows - Cove's row-level authorization filters did not bite",
  ).toBe(0);

  // The handler must read as the caller. As System it would plan every video.
  const preview = (client) =>
    client.post(`${ROUTE}/preview`, { EntityType: "video", EntityIds: videoIds });
  const ownerPreview = await preview(api);
  expect(ownerPreview.status, `preview as the owner answered ${ownerPreview.status}`).toBe(200);
  expect(
    ownerPreview.json.items.map((item) => item.fileId).sort(),
    "the owner's preview does not plan every seeded video, so an empty restricted preview would prove nothing",
  ).toEqual([...fileIds].sort());

  const restrictedPreview = await preview(restricted);
  expect(
    restrictedPreview.status,
    `preview as the restricted user answered ${restrictedPreview.status}: ${restrictedPreview.text}`,
  ).toBe(200);
  expect(
    restrictedPreview.json.items,
    "the preview planned videos the restricted principal cannot read - the extension read them past Cove's row-level filters",
  ).toEqual([]);
});

test("every endpoint refuses a caller holding no renamer permission, and answers the owner", async ({
  harness,
  api,
}) => {
  // Cove's gate looks only at permissions, never at a role's content rules. So it refuses this user, and it
  // lets the `restricted` user of the `authz` fixture through, whose content rule hides every video.
  // Cove gives an extension no way to ask.
  const noPermission = await harness.createRestrictedUser({
    username: "e2e-nopermission",
    roleName: "e2e-nopermission",
    permissions: [],
  });
  const withoutPermission = createApiClient(() => harness.baseUrl, noPermission.token);

  // From the committed wire document, so a new route is included without an edit here.
  const everyRoute = Object.entries(WIRE_DOCUMENT.paths).flatMap(([route, operations]) =>
    Object.keys(operations).map((method) => ({
      method,
      path: route.replace(/\{[^}]+\}/g, "no-such-id"),
    })),
  );
  expect(
    everyRoute.length,
    "the wire document lists no routes, so the loop below would refuse nothing",
  ).toBeGreaterThan(0);

  for (const call of everyRoute) {
    const refused =
      call.method === "get"
        ? await withoutPermission.get(call.path)
        : await withoutPermission[call.method](call.path, {});
    expect(
      refused.status,
      `${call.method.toUpperCase()} ${call.path} answered ${refused.status} to a caller holding no ` +
        `renamer permission at all: ${refused.text}`,
    ).toBe(403);
    // Only Cove names what is missing.
    expect(
      refused.json?.missing,
      `${call.method.toUpperCase()} ${call.path} was not refused by the host: ${refused.text}`,
    ).toEqual(expect.arrayContaining([expect.any(String)]));
  }

  // Shows that the route works at all. renamer-library is left out, because it would rename.
  const asOwner = await api.post(`${ROUTE}/scan-library`, {});
  expect(
    asOwner.status,
    `POST scan-library as the owner answered ${asOwner.status}: ${asOwner.text}`,
  ).toBe(202);
  const jobId = asOwner.json?.jobId;
  const runId = asOwner.json?.runId;
  expect(typeof jobId, `the enqueue carried no jobId: ${asOwner.text}`).toBe("string");
  expect(typeof runId, `the enqueue carried no runId: ${asOwner.text}`).toBe("string");
  await followJob(api, jobId, { timeoutMs: 120_000 });

  const summary = await api.get(`${ROUTE}/last-scan/${runId}`);
  expect(
    summary.status,
    `GET last-scan as the owner answered ${summary.status}: ${summary.text}`,
  ).toBe(200);
});

test("the host admits a caller to the read routes and refuses it the write and the configure routes", async ({
  harness,
}) => {
  const reader = await harness.createRestrictedUser({
    username: "e2e-reader",
    roleName: "e2e-reader",
    permissions: ["videos.read"],
  });
  const asReader = createApiClient(() => harness.baseUrl, reader.token);

  const admitted = await asReader.get(`${ROUTE}/orphaned-rules`);
  expect(admitted.status, admitted.text).toBe(200);

  // These show full paths, which Cove hides from an account without files.read.
  for (const refused of [
    await asReader.get(`${ROUTE}/library-paths`),
    await asReader.post(`${ROUTE}/preview`, { EntityType: "video", EntityIds: [1] }),
    await asReader.post(`${ROUTE}/scan-library`, {}),
    await asReader.post(`${ROUTE}/scan-rows`, {}),
  ]) {
    expect(refused.status, refused.text).toBe(403);
    expect(refused.json).toEqual({ code: "FORBIDDEN", missing: ["files.read"] });
  }

  const write = await asReader.post(`${ROUTE}/renamer-library`, {});
  expect(write.status, write.text).toBe(403);
  expect(write.json).toEqual({
    code: "FORBIDDEN",
    missing: ["videos.write", "images.write", "audios.write", "texts.write"],
  });

  const configure = await asReader.get(`${ROUTE}/options`);
  expect(configure.status, configure.text).toBe(403);
  expect(configure.json).toEqual({ code: "FORBIDDEN", missing: ["extensions.configure"] });
});

test("a scoped account still reaches what is its own: its rules, and a job it started", async ({
  authz,
}) => {
  const { restricted } = authz;

  // This user holds the permission, and a content rule hides the rows.
  const ownState = await restricted.get(`${ROUTE}/orphaned-rules`);
  expect(
    ownState.status,
    `GET orphaned-rules as the restricted user answered ${ownState.status}: ${ownState.text}`,
  ).toBe(200);

  const roots = await restricted.get(`${ROUTE}/library-paths`);
  expect(
    roots.status,
    `GET library-paths as the restricted user answered ${roots.status}: ${roots.text}`,
  ).toBe(200);

  // No job has this id. A 403 would come from Cove's gate, so a 404 shows that the handler ran.
  const status = await restricted.get(`${ROUTE}/job-status/no-such-job`);
  expect(
    status.status,
    `GET job-status as the restricted user answered ${status.status}; 403 would mean the door refused ` +
      `it, and a scoped account must be able to watch a run it started: ${status.text}`,
  ).toBe(404);
});

/** With the cookie every request here is signed in, whether or not it carries a token of its own. */
async function dropAmbientAuthority(page) {
  await page.context().clearCookies({ name: ACCESS_COOKIE_NAME });
  expect(
    (await page.context().cookies()).map((c) => c.name).filter((n) => ACCESS_COOKIE_NAME.test(n)),
    `the ${ACCESS_COOKIE} cookie survived clearCookies - ambient authority is still in play, so a 200 below would prove nothing`,
  ).toEqual([]);
}

/**
 * Waits for the answer of the save itself, because the "Unsaved changes" text goes away before it. The
 * request's headers are checked, because Cove can set the cookie again in between. `headers()` leaves the
 * cookie out, so this needs `allHeaders()`.
 */
async function saveAndAwaitWrite(page, settings, optionsPathname) {
  await dropAmbientAuthority(page);
  const write = page.waitForResponse(
    (res) => new URL(res.url()).pathname === optionsPathname && res.request().method() === "PUT",
    { timeout: 30_000 },
  );
  await settings.saveChangesButton.click();
  const response = await write;
  const headers = await response.request().allHeaders();
  expect(
    headers.authorization ?? "",
    "the PUT carried no bearer of its own - it was authenticated by something other than the host authenticated fetch",
  ).toMatch(/^Bearer /);
  expect(
    headers.cookie ?? "",
    `the PUT carried the ${ACCESS_COOKIE} cookie, so its success proves ambient authority rather than the request's own credential`,
  ).not.toContain(ACCESS_COOKIE);
  await expect(settings.unsavedChangesIndicator).toBeHidden({ timeout: 10_000 });
  return response.status();
}

// Cove accepts its access cookie when a request has no Authorization header, so a plain `fetch` would work
// too. The panel's own script needs the cookie to load. So the cookie is dropped after the panel has loaded,
// and the save then works only with the token that Cove's own fetch adds.
test("the settings panel reads and writes its options through an authenticated request", async ({
  page,
  baseUrl,
  api,
}) => {
  // Cove's own route for stored values.
  const storeRoute = `${ROUTE}/data`;
  // The extension's route, which the panel uses.
  const optionsPathname = `${ROUTE}/options`;
  const readStoredOptions = async () => {
    const stored = await api.get(storeRoute);
    expect(stored.status, `reading the options blob answered ${stored.status}`).toBe(200);
    return stored.json.options;
  };

  const seededTemplate = `$title [authenticated-${Date.now()}]`;
  const seeded = await api.put(
    `${storeRoute}/options`,
    JSON.stringify({ FilenameTemplate: seededTemplate }),
  );
  expect(seeded.status, `seeding the options blob answered ${seeded.status}`).toBe(200);

  await loginThroughUi(page, baseUrl);

  const settings = new RenamerSettingsPage(page, baseUrl);
  const firstRead = page.waitForResponse(
    (res) => new URL(res.url()).pathname === optionsPathname && res.request().method() === "GET",
    { timeout: 30_000 },
  );
  await settings.goto();

  const firstReadStatus = (await firstRead).status();
  expect(firstReadStatus, `the bundle's GET ${optionsPathname} answered ${firstReadStatus}`).toBe(
    200,
  );

  // Only a successful read puts this value in the field.
  await expect(settings.filenameTemplateInput).toHaveValue(seededTemplate, { timeout: 30_000 });

  await settings.goto();
  await expect(settings.filenameTemplateInput).toHaveValue(seededTemplate, { timeout: 30_000 });

  await dropAmbientAuthority(page);

  const editedTemplate = `${seededTemplate} edited`;
  await settings.setFilenameTemplate(editedTemplate);
  const firstWriteStatus = await saveAndAwaitWrite(page, settings, optionsPathname);
  expect(
    firstWriteStatus,
    `the panel's PUT to ${optionsPathname} answered ${firstWriteStatus} with no access cookie in play - an extension request that carries no credential of its own cannot write to the host store`,
  ).toBe(200);

  const afterFirstSave = await readStoredOptions();
  expect(JSON.parse(afterFirstSave).FilenameTemplate).toBe(editedTemplate);

  // A save replaces the whole value, so the same settings must give the same bytes.
  await settings.setFilenameTemplate(seededTemplate);
  expect(await saveAndAwaitWrite(page, settings, optionsPathname)).toBe(200);
  await settings.setFilenameTemplate(editedTemplate);
  expect(await saveAndAwaitWrite(page, settings, optionsPathname)).toBe(200);

  expect(
    await readStoredOptions(),
    "the same payload saved twice produced two different stored blobs",
  ).toBe(afterFirstSave);
});
