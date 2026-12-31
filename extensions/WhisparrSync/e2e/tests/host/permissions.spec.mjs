// Only a real Cove shows that it enforces the permissions this extension's routes declare: the
// route tests run the handlers without Cove's middleware.
//
// Authentication is on. With it off Cove gives every request a principal holding every permission,
// and no refusal below could fail. The tests share the one Cove that has it on.
import { expect, createApiClient } from "@cove-extensions/e2e";
import { ACCESS_ROUTE, DATA_ROUTE, extensionRoute, SETTINGS_ROUTE } from "../../lib/contract.mjs";
import { callbackSecret } from "../../lib/delivery-steps.mjs";
import { test } from "../../lib/whisparr-sync-fixtures.mjs";

const USE_PERMISSION = "com.alextomas955.whisparrsync.use";
const SCENE_ADD_ROUTE = extensionRoute("scene/1/add");
const REMOVE_DOWNLOAD_ROUTE = extensionRoute("scene/1/remove-download");

const SAVED_KEY = "e2ewriteonly7c41b9a6d2f80e35a1c4";
const SAVED_ADDRESS = "http://whisparr-not-started:6969";

// A member the stored options blob always carries, in the PascalCase spelling of its C# record.
const STORED_MEMBER = "UpgradeBehavior";

test.use({ coveEnv: { COVE_E2E_AUTH_ENABLED: "true" } });

// Keeps the file on one worker, and so on one Cove.
test.describe.configure({ mode: "default" });

// `@smoke` marks one test per contract with Cove that this extension rests on. `ci.yml` selects
// them on the leg that runs the newest Cove. A test whose answer comes from Whisparr does not
// belong here.
test(
  "the host admits a caller to the tier its permission names and refuses it the other",
  { tag: "@smoke" },
  async ({ harness }) => {
    const anonymous = createApiClient(() => harness.baseUrl);
    expect((await anonymous.get(ACCESS_ROUTE)).status).toBe(401);

    for (const [tier, permission, admittedTo, refusedAt, missing] of [
      ["read", "videos.read", ACCESS_ROUTE, SETTINGS_ROUTE, "extensions.configure"],
      ["configure", "extensions.configure", SETTINGS_ROUTE, ACCESS_ROUTE, "videos.read"],
    ]) {
      const { token } = await harness.createRestrictedUser({
        username: `e2e-${tier}-tier`,
        roleName: `e2e-${tier}-tier`,
        permissions: [permission],
      });
      const caller = createApiClient(() => harness.baseUrl, token);

      const admitted = await caller.get(admittedTo);
      expect(admitted.status, `GET ${admittedTo} answered: ${admitted.text}`).toBe(200);

      const refused = await caller.get(refusedAt);
      expect(refused.status, `GET ${refusedAt} answered: ${refused.text}`).toBe(403);
      expect(refused.json).toEqual({ code: "FORBIDDEN", missing: [missing] });
    }
  },
);

// Cove reads the permissions of its extensions only when it starts, so no role can have this one before
// the restart.
test(
  "a role that may only use Whisparr Sync reaches its controls and not its settings",
  { tag: "@smoke" },
  async ({ harness }) => {
    await harness.restart();
    const { token } = await harness.createRestrictedUser({
      username: "e2e-use-tier",
      roleName: "e2e-use-tier",
      permissions: ["videos.read", USE_PERMISSION],
    });
    const caller = createApiClient(() => harness.baseUrl, token);

    const access = await caller.get(ACCESS_ROUTE);
    expect(access.json, `GET ${ACCESS_ROUTE} answered: ${access.text}`).toEqual({
      canChangeWhisparr: true,
      canConfigure: false,
      canOpenSettings: false,
      canEditVideos: false,
    });

    // Past the permission, Whisparr Sync itself answers that its setup is not finished.
    const admitted = await caller.post(SCENE_ADD_ROUTE);
    expect(admitted.status, `POST ${SCENE_ADD_ROUTE} answered: ${admitted.text}`).toBe(409);

    const refused = await caller.get(SETTINGS_ROUTE);
    expect(refused.status, `GET ${SETTINGS_ROUTE} answered: ${refused.text}`).toBe(403);
    expect(refused.json).toEqual({ code: "FORBIDDEN", missing: ["extensions.configure"] });

    // This route needs two permissions, and the role has one of them.
    const removal = await caller.post(REMOVE_DOWNLOAD_ROUTE);
    expect(removal.status, `POST ${REMOVE_DOWNLOAD_ROUTE} answered: ${removal.text}`).toBe(403);
    expect(removal.json).toEqual({ code: "FORBIDDEN", missing: ["files.delete"] });
  },
);

// Cove's bulk data route returns an extension's stored values whole to any caller its permission
// filter admits, so a secret left in the store would be readable there. The address and the key
// live in a table this extension owns, so reading them back also shows that Cove applied its
// migrations.
test(
  "a saved key reaches neither the settings response nor the host's bulk data route, and the callback secret does not reach that route",
  { tag: "@smoke" },
  async ({ api }) => {
    const saved = await api.put(SETTINGS_ROUTE, {
      connection: { address: SAVED_ADDRESS, keyWrite: "replace", apiKey: SAVED_KEY },
    });
    expect(saved.status, `PUT ${SETTINGS_ROUTE} answered: ${saved.text}`).toBe(200);
    expect(saved.text).not.toContain(SAVED_KEY);

    const read = await api.get(SETTINGS_ROUTE);
    expect(read.status, `GET ${SETTINGS_ROUTE} answered: ${read.text}`).toBe(200);
    expect(read.json?.connection?.address).toBe(SAVED_ADDRESS);
    expect(read.json?.connection?.keyIsSet).toBe(true);
    expect(read.text).not.toContain(SAVED_KEY);

    const secret = await callbackSecret(api);
    const bulk = await api.get(DATA_ROUTE);
    expect(bulk.status, `GET ${DATA_ROUTE} answered: ${bulk.text}`).toBe(200);
    expect(bulk.text, "the bulk data route returned nothing of this extension").toContain(
      STORED_MEMBER,
    );
    expect(bulk.text).not.toContain(SAVED_KEY);
    expect(bulk.text).not.toContain(SAVED_ADDRESS);
    expect(bulk.text).not.toContain(secret);
  },
);
