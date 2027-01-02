/**
 * The server's answers, for the unit tests and for the browser specs. A test whose assertions read
 * a value that is not a default passes it itself. Node loads this file as it stands, so it imports
 * types only.
 */
import type {
  AccessView,
  CallbackView,
  ConnectionTestView,
  CoveAuthorizationDenial,
  DownloadRemovalResult,
  DownloadsPauseView,
  EntityMonitoringView,
  ExtensionProblemDetails,
  FoundRelease,
  FoundReleasesView,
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
  SceneCountView,
  SceneDetailView,
  SceneDownload,
  SetupCheckItem,
  SetupCheckKind,
  SetupCheckView,
  StuckDownload,
  StuckDownloadScene,
  SyncPreviewRead,
  WaitingCount,
  WhisparrHealthView,
  WhisparrSyncSettingsSaveRequest,
  WhisparrSyncSettingsSaveResult,
  WhisparrSyncSettingsView,
} from "../../wire";
import type { FollowedJob } from "./run";

export const WHISPARR_VERSION = "5.0.0.609";

// In the order the server runs them.
const KINDS: readonly SetupCheckKind[] = [
  "connection",
  "metadataSource",
  "metadataServer",
  "rootFolders",
  "renaming",
  "sceneFolders",
  "hardLinks",
  "callback",
  "monitorNewItems",
  "titleSearch",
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
  source: "stashDb",
  version: WHISPARR_VERSION,
  downloadsPaused: false,
};

/**
 * Every check after the connection still ran.
 *
 * @param failing names no subject and no folders unless it says so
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

export function setupRenaming(renaming: Partial<SetupCheckView["renaming"]>): SetupCheckView {
  return { ...SETUP_READY, renaming: { ...SETUP_READY.renaming, ...renaming } };
}

export const FULL_ACCESS: AccessView = {
  canChangeWhisparr: true,
  canConfigure: true,
  canOpenSettings: true,
  canEditVideos: true,
};

/** Every setting but the connection is as the extension ships it. */
export const STORED_SETTINGS: WhisparrSyncSettingsView = {
  connection: {
    address: "http://whisparr:6969",
    keyIsSet: true,
    recordedVersion: null,
    lastReachableAtUtc: null,
  },
  upgradeBehavior: "add",
  deletedFileBehavior: "unmonitor",
  webAddress: "",
  newVideoBehavior: "doNothing",
  performersInWhisparr: "inScenesYouOwn",
  qualityProfile: null,
};

export const NOTHING_WRITTEN: WhisparrSyncSettingsSaveRequest = {
  connection: null,
  upgradeBehavior: null,
  deletedFileBehavior: null,
  webAddress: null,
  newVideoBehavior: null,
  performersInWhisparr: null,
  qualityProfile: null,
  qualityProfileAddress: null,
};

export function savedAs(settings: WhisparrSyncSettingsView): WhisparrSyncSettingsSaveResult {
  return { settings, qualityProfileRefused: false };
}

export function qualityProfiles(overrides: Partial<QualityProfilesView> = {}): QualityProfilesView {
  return {
    address: "http://whisparr:6969",
    qualityProfiles: [{ id: 1, name: "Any", cutoffName: null }],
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

export const HEALTHY: WhisparrHealthView = { outcome: "read", messages: [] };

export function healthWarning(message: string, wikiUrl: string): WhisparrHealthView {
  return { outcome: "read", messages: [{ level: "warning", message, wikiUrl }] };
}

export const DOWNLOADS_ON: DownloadsPauseView = {
  state: "running",
  pausedAtUtc: null,
  readsNewReleases: true,
  searchesAutomatically: true,
  hasProwlarrIndexer: false,
  notReadBecause: "none",
};

export const DOWNLOADS_PAUSED: DownloadsPauseView = {
  ...DOWNLOADS_ON,
  state: "paused",
  pausedAtUtc: "2026-12-14T12:00:00Z",
  readsNewReleases: false,
  searchesAutomatically: false,
};

export const SCENE_COUNT: SceneCountView = { scenes: 1665, notCounted: 0, source: "stashDb" };

/** Before anything counted the library. */
export const NOTHING_COUNTED: SyncPreviewRead = {
  view: null,
  refusal: "none",
  syncRunning: false,
  lastSyncedAt: null,
  countRunning: false,
  lastSyncUnfinished: false,
  recountFailed: false,
  countFailed: false,
  progress: null,
};

export const NOTHING_WAITS: WaitingCount = { downloads: 0, files: 0, hasUnlistedFiles: false };

/** Each path is one no library path holds, and none can be tried again. */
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

export function bannerOf(...roots: ImportBannerRootLine[]): ImportBannerView {
  return { roots, recordsContained: 0 };
}

export function refusal(kind: RefusalKind, names: Partial<Omit<Refusal, "kind">> = {}): Refusal {
  return { kind, goneQualityProfile: null, libraryPath: null, ...names };
}

/**
 * A studio Whisparr has and does not monitor, as a change answers it. Only the monitoring read
 * carries `readsCatalogue` and `whisparrUrl`.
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
    qualityProfileId: null,
    searchName: null,
    ...overrides,
  };
}

export function monitoringRefused(
  kind: Exclude<RefusalKind, "none">,
  source: MetadataSource | null = null,
): EntityMonitoringView {
  return monitoringView({ present: null, refusal: refusal(kind), source });
}

/** A scene Whisparr has and does not monitor. */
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
    qualityProfileId: null,
    downloads: [],
    lastDownloadFailure: null,
    whisparrUrl: null,
    fileFitsScene: null,
    itemType: "scene",
    ...overrides,
  };
}

/** One that runs, for an account that may remove it. */
export function sceneDownload(overrides: Partial<SceneDownload> = {}): SceneDownload {
  return {
    stage: "downloading",
    percent: 45,
    reason: null,
    canBeRemoved: true,
    needsADecision: false,
    ...overrides,
  };
}

/** For the only download of a monitored scene, which Whisparr removed. */
export function removalResult(
  overrides: Partial<DownloadRemovalResult> = {},
): DownloadRemovalResult {
  return {
    outcome: "removed",
    refusal: refusal("none"),
    ...overrides,
  };
}

export function sceneActionResult(overrides: Partial<SceneActionResult> = {}): SceneActionResult {
  return { refusal: refusal("none"), ...overrides };
}

/** A release that Whisparr refuses and whose name says nothing of the scene. */
export function foundRelease(overrides: Partial<FoundRelease> = {}): FoundRelease {
  return {
    id: 1,
    title: "Cedar.Lane.Paper.Lanterns.720p.WEB.H264-OAR",
    indexer: "Lantern Index",
    sizeBytes: 1_503_238_553,
    publishedAt: null,
    quality: "WEBDL-1080p",
    seeders: 24,
    leechers: 3,
    fromUsenet: false,
    match: "other",
    facts: [],
    otherDate: null,
    matchedToAnotherScene: false,
    rejections: ["Unknown Movie. Unable to match to correct movie using release title."],
    sending: "notSent",
    pageUrl: null,
    downloadedAt: null,
    downloadFailed: false,
    ...overrides,
  };
}

/** A search that ended now and found nothing. */
export function foundReleases(overrides: Partial<FoundReleasesView> = {}): FoundReleasesView {
  return {
    stage: "found",
    refusal: "none",
    searchId: "search-1",
    searchedAt: new Date().toISOString(),
    noIndexerToAsk: false,
    releases: [],
    scene: {
      title: "Paper Boats",
      studio: "Northwind Films",
      releasedOn: "2024-03-05",
      performers: ["Ines Falkner", "Theo Brandt"],
      hasFile: false,
      fileQuality: null,
      fileSizeBytes: null,
      coverUrl: null,
      minutes: null,
      url: "https://stashdb.org/scenes/paper-boats",
      sourceName: "StashDB",
    },
    libraryMayHaveScene: false,
    ownedCopy: null,
    ...overrides,
  };
}

export function noReleases(stage: Exclude<FoundReleasesView["stage"], "found">): FoundReleasesView {
  return foundReleases({ stage, searchId: null, searchedAt: null, scene: null });
}

/** For a job that counted nothing. */
export function jobStatus(
  status: FollowedJob["status"],
  overrides: Partial<Omit<FollowedJob, "status">> = {},
): FollowedJob {
  return { status, ...overrides };
}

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

export const STUCK_SCENE: StuckDownloadScene = {
  id: 41,
  title: "Rooftop Garden",
  studioName: "Harbor Lane",
  releaseDate: "2024-05-17",
  coverUrl: null,
  performers: ["Mara Quill"],
  hasFile: false,
  url: "https://stashdb.org/scenes/41",
  sourceName: "StashDB",
};

export function stuckDownload(overrides: Partial<StuckDownload> = {}): StuckDownload {
  return {
    downloadId: "A1",
    name: "Harbor.Lane.24.05.17.Mara.Quill.1080p",
    heldId: STUCK_SCENE.id,
    scene: STUCK_SCENE,
    isNotAScene: false,
    reason: "Manual Import required.",
    mayImport: true,
    ...overrides,
  };
}

/** A scene the metadata source lists and Whisparr does not have. */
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
    notReleasedYet: false,
    downloads: [],
    whisparrUrl: null,
    ...overrides,
  };
}

/** For a verb that left the scene monitored. */
export function missingActionResult(
  overrides: Partial<MissingSceneActionResult> = {},
): MissingSceneActionResult {
  return {
    state: "monitored",
    refusal: refusal("none"),
    ownedCopy: null,
    ...overrides,
  };
}

/** For an add that Whisparr took. */
export function trackResult(overrides: Partial<MissingTrackResult> = {}): MissingTrackResult {
  return {
    outcome: "added",
    refusal: refusal("none"),
    ...overrides,
  };
}

/** A page that was read and lists nothing. */
export function missingPage(overrides: Partial<MissingPageView> = {}): MissingPageView {
  return {
    cards: [],
    catalogueSize: 0,
    monitoredCount: 0,
    instanceCatalogueCount: 0,
    providerCatalogueCount: null,
    onlyExcludedAreUnlisted: false,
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

/** Cove's own 403 body. */
export function permissionDenial(
  permission:
    | "videos.read"
    | "videos.write"
    | "files.delete"
    | "com.alextomas955.whisparrsync.use"
    | "extensions.configure",
): CoveAuthorizationDenial {
  return { code: "FORBIDDEN", missing: [permission] };
}

/** The 409 a change answers while the setup check named `check` fails. */
export function setupIncomplete(check: string): ExtensionProblemDetails {
  return {
    type: "urn:cove:extension:error:SETUP_INCOMPLETE",
    title: "Conflict",
    status: 409,
    detail: `Nothing was changed. Whisparr Sync setup is not finished. The ${check} check failed. Finish the setup in Settings → Extensions → Whisparr Sync.`,
    code: "SETUP_INCOMPLETE",
  };
}

/** The 409 a change answers when the Whisparr address moved after its setup checks. */
export const CONNECTION_CHANGED: ExtensionProblemDetails = {
  type: "urn:cove:extension:error:CONNECTION_CHANGED",
  title: "Conflict",
  status: 409,
  detail:
    "The Whisparr address changed after its setup checks passed, so nothing more was sent to Whisparr. Try again.",
  code: "CONNECTION_CHANGED",
};
