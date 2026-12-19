/**
 * Pure rules for the scene tab's four controls.
 *
 * A reason disables a control and a null reason enables it, so a disabled control with no stated
 * reason is unrepresentable. At most one control takes the primary variant for any input.
 */
import type {
  MetadataSource,
  SceneDetailView,
  SceneRefusalKind,
  WhisparrEntityState,
} from "../wire";
import {
  ACTION_DID_NOT_REACH_WHISPARR,
  callerMayNotReach,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  MONITOR_IN_WHISPARR,
  MONITORING_COULD_NOT_BE_READ,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  noLinkFromTheInstanceSource,
  NO_INSTANCE_CONNECTED,
  RUN_DID_NOT_FINISH,
  RUN_FINISHED,
  RUN_STARTED,
  SCENE_ADD,
  SCENE_COULD_NOT_REACH_WHISPARR,
  SCENE_EXCLUDE,
  SCENE_FILE_NOT_IN_WHISPARR,
  SCENE_IS_ALREADY_IN_WHISPARR,
  SCENE_IS_ON_THE_EXCLUSION_LIST,
  SCENE_MONITOR_NEEDS_AN_ENTRY,
  SCENE_REMOVE_EXCLUSION,
  SCENE_SEARCH,
  SCENE_SEARCH_IS_WITH_WHISPARR,
  SCENE_SEARCH_NEEDS_AN_ENTRY,
  severalLinksFromTheInstanceSource,
  UNMONITOR_IN_WHISPARR,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";

const CALLER_MAY_NOT_REACH_THIS_SCENE = callerMayNotReach("scene");

export type SceneVerb = "add" | "monitor" | "unmonitor" | "search" | "exclude" | "removeExclusion";

/** Two verbs share the exclusion control. */
type SceneControlKey = "add" | "monitor" | "search" | "exclude";

const SCENE_CONTROL_KEYS: readonly SceneControlKey[] = ["add", "monitor", "search", "exclude"];

interface SceneControl {
  readonly key: SceneControlKey;
  /** Always a fixed constant; no instance-supplied text enters it. */
  readonly label: string;
  readonly variant: "primary" | "ghost";
  /** Why it cannot be pressed, or null when it can. */
  readonly reason: string | null;
  readonly verb: SceneVerb;
}

export interface SceneControlState {
  /** The four controls, in the order the tab draws them. */
  readonly controls: readonly SceneControl[];
  /**
   * A reason two or more controls share, stated above them, or null. A reason stopping one control
   * rides that control instead.
   */
  readonly sharedReason: string | null;
  /** How many controls {@link sharedReason} stops. Zero where there is none. */
  readonly affectedControls: number;
  readonly statusLine: SceneStatusLine | null;
  readonly state: WhisparrEntityState;
}

interface SceneStatusLine {
  readonly sentence: string;
  /** Decides the tone the sentence reads in. */
  readonly failed: boolean;
}

export interface SceneReadRefusal {
  readonly sentence: string | null;
  readonly affectedControls: number;
}

// Total by type, so a member added to the wire enum fails this build. Null is a kind only a verb
// can answer, read through deriveSceneControls instead, or one of the two link refusals, which
// namingTheSource states against the source the answer named.
const SENTENCE_FOR_A_READ_REFUSAL: Record<SceneRefusalKind, string | null> = {
  none: null,
  noInstanceConnected: NO_INSTANCE_CONNECTED,
  callerMayNotReachThisScene: null,
  noIdentityInThisNamespace: null,
  severalIdentitiesInThisNamespace: null,
  didNotReachWhisparr: SCENE_COULD_NOT_REACH_WHISPARR,
  instanceRefused: INSTANCE_REFUSED,
  instanceOffersNoQualityProfile: null,
  instanceOffersNoRootFolder: null,
  noAgreedRootForThisEntity: null,
  whisparrHasNoEntryForScene: null,
  whisparrAlreadyHoldsThisScene: null,
  whisparrIsNotMonitoringThisScene: null,
  sceneIsExcluded: null,
  sceneIsNotExcluded: null,
  sceneIsAlreadyExcluded: null,
};

type VerbRefusalPlace = "sharedNotice" | "search" | "statusLine" | "theFactsSayIt";

// Total by type. `theFactsSayIt` is a refusal naming a state: every verb is followed by a re-read,
// which puts that state on the chip and the control reasons already.
const PLACE_FOR_A_VERB_REFUSAL: Record<SceneRefusalKind, VerbRefusalPlace> = {
  none: "theFactsSayIt",
  noInstanceConnected: "sharedNotice",
  callerMayNotReachThisScene: "statusLine",
  noIdentityInThisNamespace: "sharedNotice",
  severalIdentitiesInThisNamespace: "sharedNotice",
  didNotReachWhisparr: "statusLine",
  instanceRefused: "statusLine",
  instanceOffersNoQualityProfile: "statusLine",
  instanceOffersNoRootFolder: "statusLine",
  noAgreedRootForThisEntity: "statusLine",
  whisparrHasNoEntryForScene: "theFactsSayIt",
  whisparrAlreadyHoldsThisScene: "theFactsSayIt",
  whisparrIsNotMonitoringThisScene: "theFactsSayIt",
  sceneIsExcluded: "theFactsSayIt",
  sceneIsNotExcluded: "theFactsSayIt",
  sceneIsAlreadyExcluded: "theFactsSayIt",
};

// Held apart from the read's own table: a read that never arrived cannot state a status, and a
// verb that never arrived changed nothing. The two link refusals are stated by namingTheSource.
const SENTENCE_FOR_A_VERB_REFUSAL: Record<SceneRefusalKind, string | null> = {
  none: null,
  noInstanceConnected: NO_INSTANCE_CONNECTED,
  callerMayNotReachThisScene: CALLER_MAY_NOT_REACH_THIS_SCENE,
  noIdentityInThisNamespace: null,
  severalIdentitiesInThisNamespace: null,
  didNotReachWhisparr: ACTION_DID_NOT_REACH_WHISPARR,
  instanceRefused: INSTANCE_REFUSED,
  instanceOffersNoQualityProfile: INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  instanceOffersNoRootFolder: INSTANCE_OFFERS_NO_ROOT_FOLDER,
  noAgreedRootForThisEntity: NO_AGREED_ROOT_FOR_THIS_ENTITY,
  whisparrHasNoEntryForScene: null,
  whisparrAlreadyHoldsThisScene: null,
  whisparrIsNotMonitoringThisScene: null,
  sceneIsExcluded: null,
  sceneIsNotExcluded: null,
  sceneIsAlreadyExcluded: null,
};

// Total by type, so a sixth state fails this build. Never search and never the excluding half: a
// search can download a file, and an accent fill would invite that press.
const ACCENT_FILL_IN: Record<WhisparrEntityState, SceneControlKey | null> = {
  notAdded: "add",
  unmonitored: "monitor",
  monitored: null,
  excluded: "exclude",
  statusUnknown: null,
};

// Null where the state does not stop the control.
const REASON_IN: Record<WhisparrEntityState, Record<SceneControlKey, string | null>> = {
  notAdded: {
    add: null,
    monitor: SCENE_MONITOR_NEEDS_AN_ENTRY,
    search: SCENE_SEARCH_NEEDS_AN_ENTRY,
    exclude: null,
  },
  unmonitored: {
    add: SCENE_IS_ALREADY_IN_WHISPARR,
    monitor: null,
    search: null,
    exclude: null,
  },
  monitored: {
    add: SCENE_IS_ALREADY_IN_WHISPARR,
    monitor: null,
    search: null,
    exclude: null,
  },
  excluded: {
    add: SCENE_IS_ON_THE_EXCLUSION_LIST,
    monitor: SCENE_IS_ON_THE_EXCLUSION_LIST,
    search: SCENE_IS_ON_THE_EXCLUSION_LIST,
    exclude: null,
  },
  statusUnknown: {
    add: MONITORING_COULD_NOT_BE_READ,
    monitor: MONITORING_COULD_NOT_BE_READ,
    search: MONITORING_COULD_NOT_BE_READ,
    exclude: MONITORING_COULD_NOT_BE_READ,
  },
};

const EVERY_CONTROL = SCENE_CONTROL_KEYS.length;

export interface SceneControlInput {
  readonly view: SceneDetailView;
  /** A verb is on its way, so no control can be pressed. */
  readonly acting: boolean;
  /** The last verb produced no answer at all. */
  readonly actionFailed: boolean;
  readonly actionRefusal: SceneRefusalKind | null;
  /** The last search was read back off the instance under its own command id. */
  readonly searchIsWithWhisparr: boolean;
  /** Why no verb can be sent while a setup check fails, or null once every check passed. */
  readonly setupReason: string | null;
}

export function sceneReadRefusal(
  kind: SceneRefusalKind,
  source: MetadataSource | null,
): SceneReadRefusal {
  const sentence = namingTheSource(kind, source, SENTENCE_FOR_A_READ_REFUSAL[kind]);
  return { sentence, affectedControls: sentence === null ? 0 : EVERY_CONTROL };
}

// A missing or conflicting link is stated against the source the instance reads, which only the
// answer knows.
function namingTheSource(
  kind: SceneRefusalKind,
  source: MetadataSource | null,
  sentence: string | null,
): string | null {
  if (kind === "noIdentityInThisNamespace") return noLinkFromTheInstanceSource("scene", source);
  if (kind === "severalIdentitiesInThisNamespace") {
    return severalLinksFromTheInstanceSource("scene", source);
  }
  return sentence;
}

/** What the tab draws beneath the fact block for one answered read. */
export function deriveSceneControls(input: SceneControlInput): SceneControlState {
  const { view } = input;
  const { state } = view;

  const refusal = input.actionRefusal;
  const place = refusal === null ? "theFactsSayIt" : PLACE_FOR_A_VERB_REFUSAL[refusal];
  const refused =
    refusal === null
      ? null
      : namingTheSource(refusal, view.source, SENTENCE_FOR_A_VERB_REFUSAL[refusal]);

  const accent = ACCENT_FILL_IN[state];
  const stateReason = REASON_IN[state];

  // The setup reason outranks every other: the server refuses all four until it clears. The
  // in-flight reason outranks every permanent one and disables all four, not just the pressed one:
  // all four mutate the same state the tab reads back.
  const reasonFor = (permanent: string | null) =>
    input.setupReason ?? (input.acting ? WAITING_FOR_WHISPARR : permanent);
  // An unknown status stops all four, and a reason in each control's hover text alone is not seen.
  const unknown = state === "statusUnknown" ? MONITORING_COULD_NOT_BE_READ : null;
  const sharedReason = input.setupReason ?? (place === "sharedNotice" ? refused : unknown);

  const control = (
    key: SceneControlKey,
    label: string,
    verb: SceneVerb,
    permanent: string | null,
  ): SceneControl => ({
    key,
    label,
    variant: accent === key ? "primary" : "ghost",
    reason: reasonFor(permanent),
    verb,
  });

  const monitoring = state === "monitored";
  const excluded = state === "excluded";

  return {
    controls: [
      control("add", SCENE_ADD, "add", stateReason.add),
      monitoring
        ? control("monitor", UNMONITOR_IN_WHISPARR, "unmonitor", stateReason.monitor)
        : control("monitor", MONITOR_IN_WHISPARR, "monitor", stateReason.monitor),
      control("search", SCENE_SEARCH, "search", place === "search" ? refused : stateReason.search),
      // One control with two labels, so the tab never shows both.
      excluded
        ? control("exclude", SCENE_REMOVE_EXCLUSION, "removeExclusion", stateReason.exclude)
        : control("exclude", SCENE_EXCLUDE, "exclude", stateReason.exclude),
    ],
    sharedReason,
    affectedControls: sharedReason === null ? 0 : EVERY_CONTROL,
    statusLine: statusLine(input, place, refused),
    state,
  };
}

// A failure reads ahead of a refusal: a verb that never arrived cannot also have been declined. A
// refusal held on one control is stated here as well, because a control's reason is off-screen
// and in its hover text, so a press answered only there shows nothing.
function statusLine(
  input: SceneControlInput,
  place: VerbRefusalPlace,
  refused: string | null,
): SceneStatusLine | null {
  if (input.actionFailed) return { sentence: ACTION_DID_NOT_REACH_WHISPARR, failed: true };
  if (place !== "sharedNotice" && refused !== null) return { sentence: refused, failed: true };
  return input.searchIsWithWhisparr
    ? { sentence: SCENE_SEARCH_IS_WITH_WHISPARR, failed: false }
    : null;
}

/** Where the background run a Link my file press started has got to. */
export interface SceneLinkRun {
  readonly state: "running" | "completed" | "stopped";
}

export interface FileLinkInput {
  readonly view: SceneDetailView;
  /** A press on the tab is on its way, so Link my file cannot be pressed. */
  readonly acting: boolean;
  /** The last Link my file press produced no answer at all. */
  readonly failed: boolean;
  readonly refusal: SceneRefusalKind | null;
  readonly run: SceneLinkRun | null;
  /** Why no verb can be sent while a setup check fails, or null once every check passed. */
  readonly setupReason: string | null;
}

export interface FileLinkState {
  /** Null where Whisparr holds a file for the scene or Cove holds none, which draws no control. */
  readonly warning: string | null;
  /** Why Link my file cannot be pressed, or null when it can. */
  readonly reason: string | null;
  /**
   * What the last press produced. Drawn whether or not the warning is, so a run that gave Whisparr
   * the file still states its result once the warning is gone.
   */
  readonly statusLine: SceneStatusLine | null;
}

/** The Link my file control and the line its run reports. */
export function deriveFileLink(input: FileLinkInput): FileLinkState {
  const running = input.run?.state === "running";
  return {
    warning: input.view.coveFileNotInWhisparr ? SCENE_FILE_NOT_IN_WHISPARR : null,
    reason: input.setupReason ?? (input.acting || running ? WAITING_FOR_WHISPARR : null),
    statusLine: fileLinkLine(input),
  };
}

function fileLinkLine(input: FileLinkInput): SceneStatusLine | null {
  if (input.failed) return { sentence: ACTION_DID_NOT_REACH_WHISPARR, failed: true };
  if (input.refusal !== null && input.refusal !== "none") {
    const refused = namingTheSource(
      input.refusal,
      input.view.source,
      SENTENCE_FOR_A_VERB_REFUSAL[input.refusal],
    );
    return refused === null ? null : { sentence: refused, failed: true };
  }

  switch (input.run?.state) {
    case undefined:
      return null;
    case "running":
      return { sentence: RUN_STARTED, failed: false };
    case "completed":
      return { sentence: RUN_FINISHED, failed: false };
    case "stopped":
      return { sentence: RUN_DID_NOT_FINISH, failed: true };
  }
}
