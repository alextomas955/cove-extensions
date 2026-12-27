/**
 * The server's answers, for the unit tests and for the browser specs.
 *
 * The comment on a builder function says what its defaults mean. A test whose assertions read any
 * other value passes that value itself, so a default can change without moving an assertion. Node
 * loads this file as it stands, so it imports types only.
 */
import type {
  AccessView,
  BulkJobState,
  BulkJobStatus,
  CallbackView,
  ConnectionTestView,
  CoveAuthorizationDenial,
  EntityMonitoringView,
  ExtensionProblemDetails,
  ImportBannerRootLine,
  ImportBannerView,
  LibraryStatusView,
  MetadataSource,
  MissingCard,
  MissingFacetMenu,
  MissingPageView,
  MissingSceneActionResult,
  MissingTrackResult,
  QualityProfilesView,
  Refusal,
  RefusalKind,
  SceneActionResult,
  SceneDetailView,
  SetupCheckItem,
  SetupCheckKind,
  SetupCheckView,
  SyncPreviewRead,
  WhisparrHealthView,
  WhisparrSyncSettingsSaveRequest,
  WhisparrSyncSettingsSaveResult,
  WhisparrSyncSettingsView,
} from "../../wire";

export const WHISPARR_VERSION = "5.0.0.320";

// In the order the server runs them.
const KINDS: readonly SetupCheckKind[] = [
  "connection",
  "metadataSource",
  "metadataServer",
  "rootFolders",
  "renaming",
  "hardLinks",
  "libraryWritable",
  "callback",
  "monitorNewItems",
];

function passed(kind: SetupCheckKind): SetupCheckItem {
  return { kind, state: "passed", subject: null, reason: null, agreement: null };
}

export const SETUP_READY: SetupCheckView = {
  ready: true,
  checkedAtUtc: "2026-12-01T09:00:00Z",
  items: KINDS.map(passed),
  renaming: {
    renamerActive: false,
    renameMoviesTurnedOff: false,
    renameScenesTurnedOff: false,
    renameFoldersTurnedOff: false,
    acknowledged: false,
  },
  maxSelected: 1000,
  maxSearched: 100,
};

/**
 * A reading in which only `failing` fails, and every check after the connection still ran.
 *
 * @param failing the one failed item, which names no subject and no folders unless it says so
 */
export function setupFailing(
  failing: Pick<SetupCheckItem, "kind" | "reason"> &
    Partial<Pick<SetupCheckItem, "subject" | "agreement">>,
): SetupCheckView {
  return {
    ...SETUP_READY,
    ready: false,
    items: KINDS.map((kind) =>
      kind === failing.kind ? { ...passed(kind), ...failing, state: "failed" } : passed(kind),
    ),
  };
}

/** A ready reading that states `renaming` about Whisparr's own file naming. */
export function setupRenaming(renaming: Partial<SetupCheckView["renaming"]>): SetupCheckView {
  return { ...SETUP_READY, renaming: { ...SETUP_READY.renaming, ...renaming } };
}

export const FULL_ACCESS: AccessView = { canChangeWhisparr: true, canOpenSettings: true };

/** Settings that name a connection, with every other setting as the extension ships it. */
export const STORED_SETTINGS: WhisparrSyncSettingsView = {
  connection: {
    address: "http://whisparr:6969",
    keyIsSet: true,
    recordedVersion: null,
    lastReachableAtUtc: null,
  },
  upgradeBehavior: "add",
  webAddress: "",
  linkAfterScan: false,
  performersInWhisparr: "inScenesYouOwn",
  qualityProfile: null,
};

/** A save that writes nothing, for a test to add what its save writes. */
export const NOTHING_WRITTEN: WhisparrSyncSettingsSaveRequest = {
  connection: null,
  upgradeBehavior: null,
  webAddress: null,
  linkAfterScan: null,
  performersInWhisparr: null,
  qualityProfile: null,
  qualityProfileAddress: null,
};

/** What a save answers that left `settings` stored. */
export function savedAs(settings: WhisparrSyncSettingsView): WhisparrSyncSettingsSaveResult {
  return { settings, qualityProfileRefused: false };
}

/** Whisparr's quality profiles, with one to add anything with. */
export function qualityProfiles(overrides: Partial<QualityProfilesView> = {}): QualityProfilesView {
  return {
    address: "http://whisparr:6969",
    qualityProfiles: [{ id: 1, name: "Any" }],
    defaultQualityProfileId: 1,
    ...overrides,
  };
}

export const CONNECTED: ConnectionTestView = {
  kind: "connected",
  version: WHISPARR_VERSION,
  otherApplication: null,
  address: "http://whisparr:6969",
};

/** A webhook Whisparr holds. */
export function callbackView(overrides: Partial<CallbackView> = {}): CallbackView {
  return {
    status: "registered",
    registeredAddress: "http://cove:5073/api/extensions/com.alextomas955.whisparrsync/callback",
    secretHeader: "X-Cove-Whisparr-Sync-Secret",
    secret: "6d1f3a9c88b24e07",
    lastEventSecretPosition: null,
    lastImportAtUtc: null,
    refusal: null,
    registrationIsSafe: true,
    coveAddress: "http://cove:5073",
    unreached: [],
    ...overrides,
  };
}

/** Whisparr's health with nothing to report. */
export const HEALTHY: WhisparrHealthView = { outcome: "read", messages: [] };

/** Whisparr's health with one warning. */
export function healthWarning(message: string, wikiUrl: string): WhisparrHealthView {
  return { outcome: "read", messages: [{ level: "warning", message, wikiUrl }] };
}

/** The sync preview before anything counted the library. */
export const NOTHING_COUNTED: SyncPreviewRead = {
  view: null,
  refusal: "none",
  syncRunning: false,
  lastSyncedAt: null,
  recountFailed: false,
};

/** A root's line, with `paths` of its newest paths, each one no library path holds and none retryable. */
export function bannerLineFor(root: string, count: number, paths: number): ImportBannerRootLine {
  return {
    root,
    countSinceLastSuccess: count,
    newestPaths: Array.from({ length: paths }, (_, index) => ({
      path: `${root}/${String(index)}.mp4`,
      cause: "notFoundUnderAnyRoot",
      canRetry: false,
      hasSceneId: false,
    })),
  };
}

/** An import banner that carries these root lines and has contained nothing. */
export function bannerOf(...roots: ImportBannerRootLine[]): ImportBannerView {
  return { roots, recordsContained: 0 };
}

/** A refusal that names nothing, for a test to add what it names. */
export function refusal(kind: RefusalKind, names: Partial<Omit<Refusal, "kind">> = {}): Refusal {
  return { kind, goneQualityProfile: null, libraryPath: null, ...names };
}

/**
 * The monitoring of a studio Whisparr holds and does not monitor, as a change answers it. Only the
 * monitoring read carries `readsCatalogue` and `whisparrUrl`.
 */
export function monitoringView(
  overrides: Partial<EntityMonitoringView> = {},
): EntityMonitoringView {
  return {
    kind: "studio",
    present: true,
    monitored: false,
    refusal: refusal("none"),
    scope: null,
    source: null,
    whisparrUrl: null,
    readsCatalogue: null,
    jobId: null,
    ...overrides,
  };
}

/** The monitoring answered with a refusal, which establishes nothing about the studio. */
export function monitoringRefused(
  kind: Exclude<RefusalKind, "none">,
  source: MetadataSource | null = null,
): EntityMonitoringView {
  return monitoringView({ present: null, refusal: refusal(kind), source });
}

/** A scene Whisparr holds and does not monitor. */
export function sceneDetail(overrides: Partial<SceneDetailView>): SceneDetailView {
  return {
    refusal: "none",
    state: "unmonitored",
    qualityName: null,
    qualityProfileName: null,
    cutoffName: null,
    profileReadDidNotComplete: false,
    source: null,
    coveFileNotInWhisparr: false,
    download: null,
    whisparrUrl: null,
    ...overrides,
  };
}

/** What a verb on a video's scene answers once Whisparr carried it out, other than a search. */
export function sceneActionResult(overrides: Partial<SceneActionResult> = {}): SceneActionResult {
  return {
    refusal: refusal("none"),
    searchIsWithWhisparr: false,
    ...overrides,
  };
}

/** Where a job stands, for a job that counted nothing. */
export function jobStatus(
  status: BulkJobState,
  overrides: Partial<Omit<BulkJobStatus, "status">> = {},
): BulkJobStatus {
  return {
    status,
    error: null,
    summary: null,
    entitiesApplied: null,
    entitiesRefused: null,
    entitiesPassedOver: null,
    ...overrides,
  };
}

/** The status of the cards one library page asked about. */
export function libraryStatus(overrides: Partial<LibraryStatusView>): LibraryStatusView {
  return {
    kind: "video",
    rows: [],
    refusal: "none",
    moreNotAnswered: false,
    source: null,
    ...overrides,
  };
}

/** A scene the metadata source lists and Whisparr does not hold. */
export function missingCard(overrides: Partial<MissingCard> = {}): MissingCard {
  return {
    providerSceneId: "9d1f0e5c-0000-4000-8000-000000000001",
    title: "A scene the library does not hold",
    releaseDate: null,
    coverUrl: null,
    sceneUrl: null,
    studioName: null,
    description: null,
    performers: [],
    state: "notAdded",
    download: null,
    whisparrUrl: null,
    ...overrides,
  };
}

/** What a verb on a card of the Missing tab answers once it left the scene monitored. */
export function missingActionResult(
  overrides: Partial<MissingSceneActionResult> = {},
): MissingSceneActionResult {
  return {
    state: "monitored",
    refusal: refusal("none"),
    searchIsWithWhisparr: false,
    ...overrides,
  };
}

/** What an add from the Missing tab answers once Whisparr has the studio or performer. */
export function trackResult(overrides: Partial<MissingTrackResult> = {}): MissingTrackResult {
  return {
    outcome: "added",
    refusal: refusal("none"),
    ...overrides,
  };
}

/** A Missing tab page that was read and lists nothing. */
export function missingPage(overrides: Partial<MissingPageView> = {}): MissingPageView {
  return {
    cards: [],
    catalogueSize: 0,
    instanceCatalogueCount: 0,
    providerCatalogueCount: null,
    excludedCount: 0,
    unmatchedVideos: null,
    refusal: "none",
    facets: [],
    providerName: "a source",
    ...overrides,
  };
}

export const YEAR: MissingFacetMenu = {
  key: "year",
  label: "Year",
  values: [
    { value: "2024", label: "2024" },
    { value: "2023", label: "2023" },
  ],
};

export const PERFORMER: MissingFacetMenu = {
  key: "performer",
  label: "Performer",
  values: [
    { value: "p-1", label: "Ada Byron" },
    { value: "p-2", label: "Grace Hopper" },
  ],
};

/** The body of the 403 Cove answers an account that lacks `permission`. */
export function permissionDenial(
  permission: "videos.read" | "extensions.configure",
): CoveAuthorizationDenial {
  return { code: "FORBIDDEN", missing: [permission] };
}

/** The body of the 409 a change answers while the setup check named `check` fails. */
export function setupIncomplete(check: string): ExtensionProblemDetails {
  return {
    type: "urn:cove:extension:error:SETUP_INCOMPLETE",
    title: "Conflict",
    status: 409,
    detail: `Nothing was changed. Whisparr Sync setup is not finished. The ${check} check failed. Finish the setup in Settings → Extensions → Whisparr Sync.`,
    code: "SETUP_INCOMPLETE",
  };
}

/** The body of the 409 a change answers when the Whisparr address moved after its setup checks. */
export const CONNECTION_CHANGED: ExtensionProblemDetails = {
  type: "urn:cove:extension:error:CONNECTION_CHANGED",
  title: "Conflict",
  status: 409,
  detail:
    "The Whisparr address changed after its setup checks passed, so nothing more was sent to Whisparr. Try again.",
  code: "CONNECTION_CHANGED",
};
