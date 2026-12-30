import type { MetadataSource, RefusalKind } from "../../wire";
import {
  CHANGE_DID_NOT_FINISH,
  CHANGE_WAS_REFUSED,
  CHOSEN_QUALITY_PROFILE_GONE,
  COULD_NOT_REACH_WHISPARR,
  type EntityNoun,
  fillRefusal,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_DID_NOT_REPORT_THE_CHANGE,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  METADATA_SOURCE_NOT_READ,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_ROOT_FOLDER_FOR_THE_PATH,
  callerMayNotRead,
  callerMayNotReach,
  noLinkFromTheInstanceSource,
  NO_INSTANCE_CONNECTED,
  START_DATE_HAS_NO_TAG,
  type RefusalNames,
  severalLinksFromTheInstanceSource,
  VIDEO_IS_A_MOVIE,
  WHISPARR_REFUSED_THE_READ,
} from "../ui/copy";

/** An answer whose refusal can name nothing carries its kind alone. */
export interface Refused extends RefusalNames {
  readonly kind: RefusalKind;
}

const REFUSALS: Record<RefusalKind, string | null> = {
  none: null,
  notConfigured: NO_INSTANCE_CONNECTED,
  // `describeRefusal` words these three from the entity and the source its answer named.
  callerMayNotReachThisEntity: null,
  noIdentityInThisNamespace: null,
  severalIdentitiesInThisNamespace: null,
  noQualityProfile: INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  noRootFolder: INSTANCE_OFFERS_NO_ROOT_FOLDER,
  noAgreedRootForThisEntity: NO_AGREED_ROOT_FOR_THIS_ENTITY,
  noRootFolderInThisLibraryPath: NO_ROOT_FOLDER_FOR_THE_PATH,
  chosenQualityProfileGone: CHOSEN_QUALITY_PROFILE_GONE,
  didNotReachWhisparr: COULD_NOT_REACH_WHISPARR,
  instanceRefused: CHANGE_WAS_REFUSED,
  answerTooLargeToRead: INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  metadataSourceNotRead: METADATA_SOURCE_NOT_READ,
  instanceHoldsNoSuchEntity: INSTANCE_HOLDS_NO_SUCH_ENTRY,
  instanceDidNotReportTheChange: INSTANCE_DID_NOT_REPORT_THE_CHANGE,
  // The read after every action puts these states of the scene on the page.
  whisparrHasNoEntryForScene: null,
  whisparrAlreadyHoldsThisScene: null,
  whisparrIsNotMonitoringThisScene: null,
  sceneIsExcluded: null,
  sceneIsNotExcluded: null,
  sceneIsAlreadyExcluded: null,
  sceneIsAlreadyInThatState: null,
  // Only the job of a selection is answered these.
  whisparrHasNoFileForScene: null,
  fileIsAtTheWantedQuality: null,
  qualityProfileAllowsNoUpgrades: null,
  // Only the card of the Missing tab is answered this, and it names the video.
  libraryMayHaveScene: null,
  startDateHasNoTag: START_DATE_HAS_NO_TAG,
  // Only a search is refused this. Its surface words it from what the account may open.
  downloadsPaused: null,
  videoIsMovie: VIDEO_IS_A_MOVIE,
};

/**
 * @param after whether a read or an action was refused. Only an action can have changed nothing.
 */
export function describeRefusal(
  refusal: Refused,
  about: { readonly kind: EntityNoun; readonly source: MetadataSource | null },
  after: "read" | "action",
): string | null {
  const ofASceneAction = after === "action" && about.kind === "scene";
  switch (refusal.kind) {
    case "callerMayNotReachThisEntity":
      return after === "read" ? callerMayNotRead(about.kind) : callerMayNotReach(about.kind);
    case "noIdentityInThisNamespace":
      return noLinkFromTheInstanceSource(about.kind, about.source);
    case "severalIdentitiesInThisNamespace":
      return severalLinksFromTheInstanceSource(about.kind, about.source);
    // Whisparr can carry out an action whose answer never arrived.
    case "didNotReachWhisparr":
      return ofASceneAction ? CHANGE_DID_NOT_FINISH : REFUSALS[refusal.kind];
    case "instanceRefused":
      if (after === "read") return WHISPARR_REFUSED_THE_READ;
      return ofASceneAction ? INSTANCE_REFUSED : REFUSALS[refusal.kind];
    default: {
      const sentence = REFUSALS[refusal.kind];
      return sentence === null ? null : fillRefusal(sentence, refusal);
    }
  }
}
