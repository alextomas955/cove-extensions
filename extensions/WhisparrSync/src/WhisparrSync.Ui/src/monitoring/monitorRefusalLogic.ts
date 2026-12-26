/** Pure rule for how a refused read or a refused action of a studio or performer reads. */
import type { EntityMonitoringView, MonitorRefusalKind } from "../wire";
import {
  CHOSEN_QUALITY_PROFILE_GONE,
  COULD_NOT_REACH_WHISPARR,
  fillRefusal,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_ROOT_FOLDER_FOR_THE_PATH,
  callerMayNotRead,
  callerMayNotReach,
  noLinkFromTheInstanceSource,
  NO_INSTANCE_CONNECTED,
  type RefusalNames,
  severalLinksFromTheInstanceSource,
  WHISPARR_REFUSED_THE_READ,
} from "../common/ui/copy";
import {
  CHANGE_WAS_REFUSED,
  INSTANCE_DID_NOT_REPORT_THE_CHANGE,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  METADATA_SOURCE_NOT_READ,
} from "./monitoringCopy";
import type { MonitorActionAnswer } from "./monitorPressLogic";

/**
 * What each refusal of an action reads as.
 *
 * Total by type, so a kind added to the wire enum fails this build. One sentence per kind and never
 * two combined: the server has already chosen which reason the reader gets.
 */
const REFUSALS: Record<MonitorRefusalKind, string | null> = {
  none: null,
  notConfigured: NO_INSTANCE_CONNECTED,
  // These three are stated against the entity and the source its answer named, by
  // describeMonitorRefusal, so the table holds no sentence for them.
  callerMayNotReachThisEntity: null,
  noIdentityInThisNamespace: null,
  severalIdentitiesInThisNamespace: null,
  noQualityProfile: INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  noRootFolder: INSTANCE_OFFERS_NO_ROOT_FOLDER,
  noAgreedRootForThisEntity: NO_AGREED_ROOT_FOR_THIS_ENTITY,
  // describeMonitorRefusal states these two with the name the answer carries.
  noRootFolderInThisLibraryPath: null,
  chosenQualityProfileGone: null,
  didNotReachWhisparr: COULD_NOT_REACH_WHISPARR,
  instanceRefused: CHANGE_WAS_REFUSED,
  answerTooLargeToRead: INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  metadataSourceNotRead: METADATA_SOURCE_NOT_READ,
  instanceHoldsNoSuchEntity: INSTANCE_HOLDS_NO_SUCH_ENTRY,
  instanceDidNotReportTheChange: INSTANCE_DID_NOT_REPORT_THE_CHANGE,
};

/**
 * How a refusal reads, or null where nothing was refused.
 *
 * @param answer the refusal, and what it names where it names something
 * @param about the entity the refusal is about, and the source its answer named
 * @param after whether a read or an action was refused. Only an action can have changed nothing.
 */
export function describeMonitorRefusal(
  { refusal: kind, ...names }: Pick<MonitorActionAnswer, "refusal" | keyof RefusalNames>,
  about: Pick<EntityMonitoringView, "kind" | "source">,
  after: "read" | "action",
): string | null {
  switch (kind) {
    case "callerMayNotReachThisEntity":
      return after === "read" ? callerMayNotRead(about.kind) : callerMayNotReach(about.kind);
    case "noIdentityInThisNamespace":
      return noLinkFromTheInstanceSource(about.kind, about.source);
    case "severalIdentitiesInThisNamespace":
      return severalLinksFromTheInstanceSource(about.kind, about.source);
    case "noRootFolderInThisLibraryPath":
      return fillRefusal(NO_ROOT_FOLDER_FOR_THE_PATH, names);
    case "instanceRefused":
      return after === "read" ? WHISPARR_REFUSED_THE_READ : REFUSALS[kind];
    case "chosenQualityProfileGone":
      return fillRefusal(CHOSEN_QUALITY_PROFILE_GONE, names);
    default:
      return REFUSALS[kind];
  }
}
