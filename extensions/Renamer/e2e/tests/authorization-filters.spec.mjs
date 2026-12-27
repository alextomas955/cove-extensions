// What needs Cove's sign-in on: its row-level authorization filters, its permission gate, and the
// credential the settings panel's own requests carry.
//
// The filters install only under Npgsql: `CoveContext.OnModelCreating` configures them inside its
// provider branch, so a SQLite-backed test has no filters to observe at all. The suite's containers
// run auth off by default, so every request there resolves to a bypass principal whatever it
// carries. The flag is instance-global, so this file boots an auth-on instance of its own. A test that
// needs sign-in on goes in this file and shares it.
//
// Which principal discriminates, and why this role holds a write permission and still sees nothing,
// are on the harness's `createRestrictedUser`. Hence this spec's first assertions, which are that
// the principal it drives is not the bypass one.
import { test as base, expect, createApiClient, loginThroughUi } from "@cove-extensions/e2e";
import { startHarness } from "@cove-extensions/e2e/harness";
import { seedVideo } from "@cove-extensions/e2e/seed-media";
import { RENAMER_EXTENSION } from "../lib/renamer-fixtures.mjs";
import { RenamerSettingsPage } from "../lib/pages/renamer-settings-page.mjs";
import { pollRenamerJob } from "../lib/poll-renamer-job.mjs";
import { readFileSync } from "node:fs";
import path from "node:path";

const WIRE_DOCUMENT = JSON.parse(
  readFileSync(path.join(import.meta.dirname, "..", "..", "wire", "openapi.json"), "utf8"),
);
const WIRE_ROUTE_BASE = `/api/extensions/${
  JSON.parse(readFileSync(RENAMER_EXTENSION.manifestPath, "utf8")).id
}`;

// Every assertion below compares two live responses to each other, so nothing depends on this
// number beyond the library being provably non-empty for the owner, which is what makes the
// restricted user's empty result mean something.
const SEEDED_VIDEOS = 3;

const RESTRICTED_PERMISSIONS = ["videos.write"];

const ACCESS_COOKIE = "cove_access_token";
// The host appends its port to the name, and still reads the name without one.
const ACCESS_COOKIE_NAME = new RegExp(`^${ACCESS_COOKIE}(_\\d+)?$`);

const test = base.extend({
  // Worker-scoped: no test changes what another one reads, and the file runs them in order on one worker
  // below. A failed test restarts the worker, so a retry gets an instance of its own.
  authz: [
    async ({}, use) => {
      const harness = await startHarness({ env: { COVE_E2E_AUTH_ENABLED: "true" } });
      try {
        await harness.bootstrapOwner();
        const { id: extensionId } = await harness.installExtension(RENAMER_EXTENSION);

        const videoIds = [];
        const fileIds = [];
        for (let i = 0; i < SEEDED_VIDEOS; i++) {
          const video = await seedVideo({
            container: harness.container,
            baseUrl: harness.baseUrl,
            token: harness.token,
          });
          videoIds.push(video.id);
          fileIds.push(video.files[0].id);
        }

        const restricted = await harness.createRestrictedUser({
          permissions: RESTRICTED_PERMISSIONS,
          denyReadEntityKinds: ["video"],
        });

        await use({
          harness,
          routeBase: `/api/extensions/${extensionId}`,
          videoIds,
          fileIds,
          owner: createApiClient(() => harness.baseUrl, harness.token),
          restricted: createApiClient(() => harness.baseUrl, restricted.token),
        });
      } finally {
        await harness.stop();
      }
    },
    { scope: "worker" },
  ],
  // The shared `page` fixture opens and diagnoses this address, so it never boots the auth-off Cove.
  baseUrl: async ({ authz }, use) => {
    await use(authz.harness.baseUrl);
  },
});

test.describe.configure({ mode: "default" });

/** Reads a video page as whoever `api` carries, returning the host's own total for the request. */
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
  authz,
}) => {
  const { owner, restricted, routeBase, videoIds, fileIds } = authz;

  // The principal being driven has to be one the filters apply to. Without this pair, the spec
  // reports green while the host does nothing.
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

  // Held, not missing. A zero-row read below has to be the filter answering false, not the endpoint
  // refusing the caller: those are different defects and only one of them is silent.
  expect(
    permissions,
    "the restricted principal does not hold videos.read, so an empty video read would be a permission refusal rather than a filter decision",
  ).toContain("videos.read");

  // The deny rule contributes no allow, so the principal carries no read grant to fall back on.
  expect(
    me.json?.readGrantedEntityKinds ?? [],
    "the restricted role carries a read grant for videos, so the deny rule is not the only thing deciding",
  ).not.toContain("video");

  const ownerTotal = await readVideoTotal(owner, "the owner");
  const restrictedTotal = await readVideoTotal(restricted, "the restricted user");

  expect(
    ownerTotal,
    "the owner sees no videos, so the library is empty and a restricted count of zero would prove nothing",
  ).toBeGreaterThan(0);
  expect(
    restrictedTotal,
    "the restricted principal can read video rows - Cove's row-level authorization filters did not bite",
  ).toBe(0);

  // The extension's own read, over the same ids. The handler plans from the caller's request-scoped
  // context, so the filters above must reach it; a handler reading as System would plan every video
  // for a caller who can read none of them.
  const preview = (api) =>
    api.post(`${routeBase}/preview`, { EntityType: "video", EntityIds: videoIds });
  const ownerPreview = await preview(owner);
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
  authz,
}) => {
  const { owner, harness, routeBase } = authz;

  // `RequireCovePermission` is evaluated against the caller's permissions alone and never consults
  // role content rules. So it refuses a caller holding no permission, and it does not refuse one
  // that holds the permission while a content rule denies it rows. The `restricted` fixture user is
  // the second kind and still reaches these routes, which the next test pins.
  //
  // Refusing that caller would need the content-rule check Cove applies to its own routes with
  // [RequiresUnscopedEntityAccess], an MVC action filter that never reaches a minimal-API endpoint.
  // `IAuthorizationService` offers no unrestricted-access query either, so an extension could only
  // get there by reading RoleContentRules itself - a host table outside the extension surface.
  const noPermission = await harness.createRestrictedUser({
    username: "e2e-nopermission",
    roleName: "e2e-nopermission",
    permissions: [],
  });
  const withoutPermission = createApiClient(() => harness.baseUrl, noPermission.token);

  // Every route the extension ships, read from the wire document a C# test emits from the endpoint
  // registrations and holds to the committed copy, so a route added later joins this loop unedited.
  // Each declares a Cove permission gate, which the host evaluates before any body is bound.
  const everyRoute = Object.entries(WIRE_DOCUMENT.paths).flatMap(([route, operations]) =>
    Object.keys(operations).map((method) => ({
      method,
      path: route.replace(WIRE_ROUTE_BASE, routeBase).replace(/\{[^}]+\}/g, "no-such-id"),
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
  }

  // Driven as the owner too: the refusals above would all pass against an endpoint broken for
  // everyone. `renamer-library` is left out, because this is the boundary and not a rename.
  const asOwner = await owner.post(`${routeBase}/scan-library`, {});
  expect(
    asOwner.status,
    `POST scan-library as the owner answered ${asOwner.status}: ${asOwner.text}`,
  ).toBe(202);
  const jobId = asOwner.json?.jobId;
  const runId = asOwner.json?.runId;
  expect(typeof jobId, `the enqueue carried no jobId: ${asOwner.text}`).toBe("string");
  expect(typeof runId, `the enqueue carried no runId: ${asOwner.text}`).toBe("string");
  const job = await pollRenamerJob(owner, routeBase, jobId, { timeoutMs: 120_000 });
  expect(
    job?.status?.toLowerCase(),
    `the scan job did not complete (status ${job?.status}, error ${job?.error})`,
  ).toBe("completed");

  const summary = await owner.get(`${routeBase}/last-scan/${runId}`);
  expect(
    summary.status,
    `GET last-scan as the owner answered ${summary.status}: ${summary.text}`,
  ).toBe(200);
});

test("a scoped account still reaches what is its own: its rules, and a job it started", async ({
  authz,
}) => {
  const { restricted, routeBase } = authz;

  // This caller holds a renamer permission; what limits it is a role content rule denying it rows.
  // A permission policy does not consult those, so it passes every door the previous test refuses.
  const ownState = await restricted.get(`${routeBase}/orphaned-rules`);
  expect(
    ownState.status,
    `GET orphaned-rules as the restricted user answered ${ownState.status}: ${ownState.text}`,
  ).toBe(200);

  const roots = await restricted.get(`${routeBase}/library-paths`);
  expect(
    roots.status,
    `GET library-paths as the restricted user answered ${roots.status}: ${roots.text}`,
  ).toBe(200);

  // Cove gates its own job route on an unrestricted grant, which is why the extension serves job
  // status itself: without it a scoped caller could start work it could never watch.
  //
  // Asked with an id no job answers to, deliberately. 403 would mean the caller never got past
  // authorization, while 404 is the handler's own-jobs check answering, so 404 proves reachability
  // without needing a job to exist.
  const status = await restricted.get(`${routeBase}/job-status/no-such-job`);
  expect(
    status.status,
    `GET job-status as the restricted user answered ${status.status}; 403 would mean the door refused ` +
      `it, and a scoped account must be able to watch a run it started: ${status.text}`,
  ).toBe(404);
});

/**
 * Drops the access cookie and proves it is gone. With that cookie in place every assertion in this
 * spec passes whether or not the request carries a credential of its own, and an unasserted
 * `clearCookies` can stop clearing (its filter semantics are Playwright's to change) or clear a
 * cookie the host has since started setting on a second path, with nothing to say so.
 */
async function dropAmbientAuthority(page) {
  await page.context().clearCookies({ name: ACCESS_COOKIE_NAME });
  expect(
    (await page.context().cookies()).map((c) => c.name).filter((n) => ACCESS_COOKIE_NAME.test(n)),
    `the ${ACCESS_COOKIE} cookie survived clearCookies - ambient authority is still in play, so a 200 below would prove nothing`,
  ).toEqual([]);
}

/**
 * Clicks Save and waits for that save's own write to answer, returning its status. Gating on the
 * "Unsaved changes" indicator alone is not enough: it hides on the panel's local state, so a second
 * save can be driven before the first write has landed and the two arrive out of order.
 *
 * Dropping the cookie again first only narrows the window, it does not close it: a 401 on any
 * request in between drives the app's own refresh, and the host re-issues the access cookie on that
 * response. A drop asserted at t=drop says nothing about what the request carried at t=put, so the
 * headers of the exercised request are read instead.
 *
 * `allHeaders()`, not `headers()`: the latter strips cookie-related headers, so a `not.toContain`
 * against it would pass no matter what the request actually carried.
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

// A logged-in browser holds a `cove_access_token_<port>` cookie, and the host's principal middleware
// falls back to that cookie whenever a request carries no Authorization header - so an extension calling
// plain `fetch` same-origin is authenticated by ambient authority and answers 200 either way. That
// cookie also delivers the extension's own UI bundle (`/api/extensions/assets/...` requires
// ExtensionsRead and a module import cannot carry a bearer), so the panel cannot mount without it.
//
// So the panel mounts and reads with the cookie, then the cookie is dropped and the write is exercised
// on the already-mounted panel. A logged-in session whose access cookie has lapsed is ordinary - the
// cookie expires with the access token while the refresh session lasts days - and in that state the
// only credential left is the bearer the app holds, which an extension can reach only through the
// host's authenticated fetch.
test("the settings panel reads and writes its options through an authenticated request", async ({
  page,
  baseUrl,
  authz,
}) => {
  const { owner, routeBase } = authz;
  // The host's store route, which this test uses to seed and read the blob out of band.
  const storeRoute = `${routeBase}/data`;
  // The extension's own settings route, which is the one the panel itself reads and writes.
  const optionsPathname = `${routeBase}/options`;
  /** The stored options blob as the raw string the host holds. */
  const readStoredOptions = async () => {
    const stored = await owner.get(storeRoute);
    expect(stored.status, `reading the options blob answered ${stored.status}`).toBe(200);
    return stored.json.options;
  };

  const seededTemplate = `$title [authenticated-${Date.now()}]`;
  const seeded = await owner.put(
    `${storeRoute}/options`,
    JSON.stringify({ FilenameTemplate: seededTemplate }),
  );
  expect(seeded.status, `seeding the options blob answered ${seeded.status}`).toBe(200);

  await loginThroughUi(page);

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

  // The seeded value can only reach the input if that read returned 200, parsed, and flowed through
  // the panel; a failed read leaves the panel on its load-error path showing built-in defaults.
  await expect(settings.filenameTemplateInput).toHaveValue(seededTemplate, { timeout: 30_000 });

  // A remount reads the blob again, so the second load is a second authenticated read.
  await settings.goto();
  await expect(settings.filenameTemplateInput).toHaveValue(seededTemplate, { timeout: 30_000 });

  // Ambient authority gone, session intact - from here only a request carrying the app's own bearer
  // can reach the host store. The panel is already mounted, so its bundle (itself cookie-delivered)
  // is not refetched and this isolates the extension's request from how it was delivered.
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

  // Save the identical payload again after a round trip through another value. A save is a full
  // replacement, so a second write of the same payload that differs byte-for-byte means something
  // is being carried in that the panel did not read out.
  await settings.setFilenameTemplate(seededTemplate);
  expect(await saveAndAwaitWrite(page, settings, optionsPathname)).toBe(200);
  await settings.setFilenameTemplate(editedTemplate);
  expect(await saveAndAwaitWrite(page, settings, optionsPathname)).toBe(200);

  expect(
    await readStoredOptions(),
    "the same payload saved twice produced two different stored blobs",
  ).toBe(afterFirstSave);
});
