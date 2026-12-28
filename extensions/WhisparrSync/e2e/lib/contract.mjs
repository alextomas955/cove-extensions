// The addresses and spellings the specs use. A value a spec asserts stays written out where it is
// asserted.
import { join } from "node:path";

export const EXTENSION_ID = "com.alextomas955.whisparrsync";

export const extensionRoute = (path) => `/api/extensions/${EXTENSION_ID}/${path}`;

export const SETTINGS_ROUTE = extensionRoute("settings");
export const DATA_ROUTE = extensionRoute("data");
export const CALLBACK_ROUTE = extensionRoute("callback");
export const CALLBACK_STATUS_ROUTE = extensionRoute("callback/status");
export const CALLBACK_REGISTER_ROUTE = extensionRoute("callback/register");
export const ACCESS_ROUTE = extensionRoute("access");
export const IMPORT_BANNER_ROUTE = extensionRoute("import/banner");
export const SETUP_CHECK_ROUTE = extensionRoute("setup/check");

// The host's own, not this extension's.
export const DISABLE_ROUTE = extensionRoute("disable");
export const ENABLE_ROUTE = extensionRoute("enable");

/** The key of the extension's one stored value on Cove's bulk data route. */
export const OPTIONS_KEY = "options";

/** A page address, not a route. */
export const SETTINGS_PAGE_PATH = "/settings/whisparr-sync";

export const SECRET_HEADER = "X-Cove-Whisparr-Sync-Secret";

/** The agent the pinned build sends, copied from a real delivery. */
export const USER_AGENT = "Whisparr/5.0.0.320 (alpine 3.23.8)";

/**
 * The source the fixture instance identifies a scene against. Written out by hand, so that it does
 * not agree with whatever the product says.
 */
export const STASHDB_ENDPOINT = "https://stashdb.org/graphql";

/** How often the extension's worker wakes under test. */
export const WORKER_PERIOD_SECONDS = 2;

export const WORKER_PERIOD_VARIABLE = "WHISPARRSYNC_WORKER_PERIOD_SECONDS";

/**
 * The root folder of a seeded entity where a spec names no other mount. The library's own volume is
 * mounted there.
 */
export const WHISPARR_ROOT = "/whisparr-media";

/** The library root inside Cove's own container, which no other container reaches. */
export const COVE_ROOT = "/data";

/** The library root on the volume that Whisparr mounts too, as Cove spells it. */
export const COVE_SHARED = "/shared";

/**
 * The library root on a device of its own, which only Cove mounts. It is a tmpfs mount, because
 * Docker's named volumes share one filesystem and a move between two of them is an ordinary rename.
 */
export const OTHER_DRIVE = "/data2";

/** Every library root of a fresh installation. */
export const COVE_ROOTS = [COVE_ROOT, OTHER_DRIVE, COVE_SHARED];

const FIXTURES = join(
  import.meta.dirname,
  "..",
  "..",
  "src",
  "WhisparrSync.Tests",
  "TestSupport",
  "Fixtures",
);

/** The import delivery the pinned build really sent, captured beside the backend tests. */
export const CAPTURED_DELIVERY = join(FIXTURES, "whisparr-v5-5.0.0.320-download-delivery.json");
