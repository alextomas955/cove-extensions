/** Pure rule for how a refused read or a refused action of a studio, a performer or a scene reads. */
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
  type RefusalNames,
  severalLinksFromTheInstanceSource,
  WHISPARR_REFUSED_THE_READ,
} from "../ui/copy";

/** A refusal and what it names. An answer whose refusal can name nothing carries its kind alone. */
export interface Refused extends RefusalNames {
  readonly kind: RefusalKind;
}

/**
 * What each refusal reads as.
 *
 * Total by type, so a kind added to the wire enum fails this build. One sentence per kind and never
 * two combined: the server has already chosen which reason the reader gets.
 */
const REFUSALS: Record<RefusalKind, string | null> = {
  none: null,
  notConfigured: NO_INSTANCE_CONNECTED,
  // These three are stated against the entity and the source its answer named, by describeRefusal,
  // so the table holds no sentence for them.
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
  // Each of these names a state of the scene. The read after every action puts that state on the
  // page.
  whisparrHasNoEntryForScene: null,
  whisparrAlreadyHoldsThisScene: null,
  whisparrIsNotMonitoringThisScene: null,
  sceneIsExcluded: null,
  sceneIsNotExcluded: null,
  sceneIsAlreadyExcluded: null,
  sceneIsAlreadyInThatState: null,
};

/**
 * How a refusal reads, or null where there is nothing to say of it.
 *
 * @param about what the refusal is about, and the source its answer named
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
    // Whisparr can carry out an action whose answer never arrived, so this does not say that nothing
    // was changed.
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
