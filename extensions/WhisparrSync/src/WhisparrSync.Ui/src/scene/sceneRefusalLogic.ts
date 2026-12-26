/** Pure rules for what the scene tab says of a read or a verb that was refused. */
import type { MetadataSource, SceneRefusalKind } from "../wire";
import {
  callerMayNotReach,
  callerMayNotRead,
  CHANGE_DID_NOT_FINISH,
  CHOSEN_QUALITY_PROFILE_GONE,
  COULD_NOT_REACH_WHISPARR,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_ROOT_FOLDER_FOR_THE_PATH,
  noLinkFromTheInstanceSource,
  NO_INSTANCE_CONNECTED,
  severalLinksFromTheInstanceSource,
  WHISPARR_REFUSED_THE_READ,
} from "../common/ui/copy";

// Total by type, so a member added to the wire enum fails this build. Null is a kind only a verb
// can answer, or one of the two link refusals, which namingTheSource states.
const SENTENCE_FOR_A_READ_REFUSAL: Record<SceneRefusalKind, string | null> = {
  none: null,
  noInstanceConnected: NO_INSTANCE_CONNECTED,
  callerMayNotReachThisScene: callerMayNotRead("scene"),
  noIdentityInThisNamespace: null,
  severalIdentitiesInThisNamespace: null,
  didNotReachWhisparr: COULD_NOT_REACH_WHISPARR,
  instanceRefused: WHISPARR_REFUSED_THE_READ,
  answerTooLargeToRead: INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  instanceOffersNoQualityProfile: null,
  instanceOffersNoRootFolder: null,
  noAgreedRootForThisEntity: null,
  noRootFolderInThisLibraryPath: null,
  chosenQualityProfileGone: null,
  whisparrHasNoEntryForScene: null,
  whisparrAlreadyHoldsThisScene: null,
  whisparrIsNotMonitoringThisScene: null,
  sceneIsExcluded: null,
  sceneIsNotExcluded: null,
  sceneIsAlreadyExcluded: null,
  sceneIsAlreadyInThatState: null,
};

// Total by type. Null is a refusal naming a state: every verb is followed by a read, which puts
// that state on the tab. Whisparr can carry out a verb whose answer never arrived, so that sentence
// does not say that nothing was changed.
const SENTENCE_FOR_A_VERB_REFUSAL: Record<SceneRefusalKind, string | null> = {
  none: null,
  noInstanceConnected: NO_INSTANCE_CONNECTED,
  callerMayNotReachThisScene: callerMayNotReach("scene"),
  noIdentityInThisNamespace: null,
  severalIdentitiesInThisNamespace: null,
  didNotReachWhisparr: CHANGE_DID_NOT_FINISH,
  instanceRefused: INSTANCE_REFUSED,
  answerTooLargeToRead: INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  instanceOffersNoQualityProfile: INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  instanceOffersNoRootFolder: INSTANCE_OFFERS_NO_ROOT_FOLDER,
  noAgreedRootForThisEntity: NO_AGREED_ROOT_FOR_THIS_ENTITY,
  noRootFolderInThisLibraryPath: NO_ROOT_FOLDER_FOR_THE_PATH,
  chosenQualityProfileGone: CHOSEN_QUALITY_PROFILE_GONE,
  whisparrHasNoEntryForScene: null,
  whisparrAlreadyHoldsThisScene: null,
  whisparrIsNotMonitoringThisScene: null,
  sceneIsExcluded: null,
  sceneIsNotExcluded: null,
  sceneIsAlreadyExcluded: null,
  sceneIsAlreadyInThatState: null,
};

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

/** Why a read established nothing about the scene, or null where it did. */
export function sceneReadRefusal(
  kind: SceneRefusalKind,
  source: MetadataSource | null,
): string | null {
  return namingTheSource(kind, source, SENTENCE_FOR_A_READ_REFUSAL[kind]);
}

export function verbRefusal(kind: SceneRefusalKind, source: MetadataSource | null): string | null {
  return namingTheSource(kind, source, SENTENCE_FOR_A_VERB_REFUSAL[kind]);
}
