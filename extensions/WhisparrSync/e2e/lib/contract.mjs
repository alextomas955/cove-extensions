// The addresses and spellings the specs use. A value a spec asserts stays written out where it is
// asserted.
import { join } from "node:path";

import { CONNECT_ADDRESS_HELPER } from "../../src/WhisparrSync.Ui/src/settings/settingsCopy.ts";

/** This extension's own id, as its manifest declares it. */
export const EXTENSION_ID = "com.alextomas955.whisparrsync";

/** One of this extension's own routes, addressed the way the host mounts them. */
export const extensionRoute = (path) => `/api/extensions/${EXTENSION_ID}/${path}`;

export const SETTINGS_ROUTE = extensionRoute("settings");
export const DATA_ROUTE = extensionRoute("data");
export const CALLBACK_ROUTE = extensionRoute("callback");
export const CALLBACK_STATUS_ROUTE = extensionRoute("callback/status");
export const CALLBACK_REGISTER_ROUTE = extensionRoute("callback/register");
export const HOST_CONFIGURATION_ROUTE = extensionRoute("host-configuration");
export const IMPORT_BANNER_ROUTE = extensionRoute("import/banner");
export const SETUP_CHECK_ROUTE = extensionRoute("setup/check");

// The host's own, not this extension's.
export const DISABLE_ROUTE = extensionRoute("disable");
export const ENABLE_ROUTE = extensionRoute("enable");

/** The key this extension's one stored blob travels under on the host's bulk data route. */
export const OPTIONS_KEY = "options";

/** Where the settings tab renders, which is a page address rather than a route. */
export const SETTINGS_PAGE_PATH = "/settings/whisparr-sync";

/**
 * A sentence only the panel this extension ships draws, so seeing it means the bundle ran. The host
 * draws the tab button, the heading and the description from the manifest alone.
 */
export const SETTINGS_PANEL_SENTENCE = CONNECT_ADDRESS_HELPER;

/** The header an inbound delivery carries its shared secret in. */
export const SECRET_HEADER = "X-Cove-Whisparr-Sync-Secret";

/** The agent the pinned build sends on a delivery, transcribed from one it really sent. */
export const USER_AGENT = "Whisparr/5.0.0.320 (alpine 3.23.8)";

/**
 * The source the fixture instance identifies a scene against, transcribed by hand so it does not
 * agree with whatever the product says.
 */
export const STASHDB_ENDPOINT = "https://stashdb.org/graphql";

/**
 * The shortest backstop interval the extension takes from BACKSTOP_FLOOR_VARIABLE, transcribed from
 * `WhisparrSyncOptions.ShortenedFloorSeconds`. A pass follows a restart after one interval. The
 * variable is honoured downward only, so a number above the shipped floor changes nothing.
 */
export const BACKSTOP_INTERVAL_FLOOR_SECONDS = 2;

export const BACKSTOP_FLOOR_VARIABLE = "WHISPARRSYNC_BACKSTOP_FLOOR_SECONDS";

/**
 * The root a seeded Whisparr entity is registered under, where a spec names no other mount. The
 * library's own volume is mounted there, so the root agrees with Cove's spelling of that volume.
 */
export const WHISPARR_ROOT = "/whisparr-media";

/** The library root inside Cove's own container, which no other container reaches. */
export const COVE_ROOT = "/data";

/** The library root on the volume that Whisparr mounts too, as Cove spells it. */
export const COVE_SHARED = "/shared";

/**
 * The library root on a device of its own, which only Cove mounts. It is a tmpfs mount: Docker's named
 * volumes share one host filesystem, so a move between two of them would be an ordinary rename.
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

/**
 * How long an absence is watched for before it is reported as one. A command the instance has not
 * issued yet is indistinguishable from one it will never issue.
 */
export const SETTLE_DWELL_MS = 8_000;
