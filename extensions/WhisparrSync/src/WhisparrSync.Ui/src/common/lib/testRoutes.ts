/**
 * The type of the answer each route gives, for the scripted host in `testHost`.
 *
 * A route's path and its answer both come from the generated wire types. The method is written here,
 * because those types do not carry it.
 */
import type * as Wire from "../../wire/types.gen";

/**
 * A success body as the server sends it: every member is there at every depth, and one with no value
 * is null. The wire types mark a member optional where its C# parameter has a default value.
 */
export type Sent<Body> = { [Member in keyof Body]-?: Sent<Body[Member]> };

interface On<Method extends string, Data extends { url: string }, Responses> {
  readonly method: Method;
  readonly url: Data["url"] extends `/api/extensions/com.alextomas955.whisparrsync/${infer Route}`
    ? Route
    : never;
  readonly answer: Sent<Responses[keyof Responses]>;
}

type Operation =
  | On<"POST", Wire.WhisparrSyncTestConnectionData, Wire.WhisparrSyncTestConnectionResponses>
  | On<"GET", Wire.WhisparrSyncGetSettingsData, Wire.WhisparrSyncGetSettingsResponses>
  | On<"PUT", Wire.WhisparrSyncSaveSettingsData, Wire.WhisparrSyncSaveSettingsResponses>
  | On<"GET", Wire.WhisparrSyncGetImportBannerData, Wire.WhisparrSyncGetImportBannerResponses>
  | On<
      "POST",
      Wire.WhisparrSyncDismissImportBannerData,
      Wire.WhisparrSyncDismissImportBannerResponses
    >
  | On<"POST", Wire.WhisparrSyncRetryImportData, Wire.WhisparrSyncRetryImportResponses>
  | On<"GET", Wire.WhisparrSyncGetQualityProfilesData, Wire.WhisparrSyncGetQualityProfilesResponses>
  | On<"GET", Wire.WhisparrSyncGetFolderMappingsData, Wire.WhisparrSyncGetFolderMappingsResponses>
  | On<"PUT", Wire.WhisparrSyncSaveFolderMappingsData, Wire.WhisparrSyncSaveFolderMappingsResponses>
  | On<"GET", Wire.WhisparrSyncGetSetupCheckData, Wire.WhisparrSyncGetSetupCheckResponses>
  | On<"POST", Wire.WhisparrSyncRunSetupCheckData, Wire.WhisparrSyncRunSetupCheckResponses>
  | On<"POST", Wire.WhisparrSyncActOnRenamingData, Wire.WhisparrSyncActOnRenamingResponses>
  | On<
      "POST",
      Wire.WhisparrSyncChangeSetupSettingData,
      Wire.WhisparrSyncChangeSetupSettingResponses
    >
  | On<"POST", Wire.WhisparrSyncReadSetupAgainData, Wire.WhisparrSyncReadSetupAgainResponses>
  | On<"GET", Wire.WhisparrSyncGetAccessData, Wire.WhisparrSyncGetAccessResponses>
  | On<"GET", Wire.WhisparrSyncGetWhisparrHealthData, Wire.WhisparrSyncGetWhisparrHealthResponses>
  | On<"GET", Wire.WhisparrSyncGetActivityData, Wire.WhisparrSyncGetActivityResponses>
  | On<"GET", Wire.WhisparrSyncGetMonitoringData, Wire.WhisparrSyncGetMonitoringResponses>
  | On<"POST", Wire.WhisparrSyncMonitorData, Wire.WhisparrSyncMonitorResponses>
  | On<"POST", Wire.WhisparrSyncUnmonitorData, Wire.WhisparrSyncUnmonitorResponses>
  | On<
      "POST",
      Wire.WhisparrSyncSearchAllMonitoredData,
      Wire.WhisparrSyncSearchAllMonitoredResponses
    >
  | On<"POST", Wire.WhisparrSyncSetMonitorScopeData, Wire.WhisparrSyncSetMonitorScopeResponses>
  | On<"POST", Wire.WhisparrSyncReflectOwnedData, Wire.WhisparrSyncReflectOwnedResponses>
  | On<"POST", Wire.WhisparrSyncAddAllMissingData, Wire.WhisparrSyncAddAllMissingResponses>
  | On<"POST", Wire.WhisparrSyncBulkMonitorData, Wire.WhisparrSyncBulkMonitorResponses>
  | On<"GET", Wire.WhisparrSyncGetJobStatusData, Wire.WhisparrSyncGetJobStatusResponses>
  | On<"GET", Wire.WhisparrSyncGetMissingPageData, Wire.WhisparrSyncGetMissingPageResponses>
  | On<"GET", Wire.WhisparrSyncGetMissingCountData, Wire.WhisparrSyncGetMissingCountResponses>
  | On<
      "POST",
      Wire.WhisparrSyncMonitorMissingSelectionData,
      Wire.WhisparrSyncMonitorMissingSelectionResponses
    >
  | On<
      "GET",
      Wire.WhisparrSyncGetMissingEntryOfferData,
      Wire.WhisparrSyncGetMissingEntryOfferResponses
    >
  | On<"POST", Wire.WhisparrSyncTrackMissingEntryData, Wire.WhisparrSyncTrackMissingEntryResponses>
  | On<"POST", Wire.WhisparrSyncMonitorAllMissingData, Wire.WhisparrSyncMonitorAllMissingResponses>
  | On<
      "POST",
      Wire.WhisparrSyncUnmonitorAllMissingData,
      Wire.WhisparrSyncUnmonitorAllMissingResponses
    >
  | On<
      "POST",
      Wire.WhisparrSyncMonitorMissingSceneData,
      Wire.WhisparrSyncMonitorMissingSceneResponses
    >
  | On<
      "POST",
      Wire.WhisparrSyncUnmonitorMissingSceneData,
      Wire.WhisparrSyncUnmonitorMissingSceneResponses
    >
  | On<
      "POST",
      Wire.WhisparrSyncSearchMissingSceneData,
      Wire.WhisparrSyncSearchMissingSceneResponses
    >
  | On<"GET", Wire.WhisparrSyncGetSceneDetailData, Wire.WhisparrSyncGetSceneDetailResponses>
  | On<"POST", Wire.WhisparrSyncAddSceneData, Wire.WhisparrSyncAddSceneResponses>
  | On<"POST", Wire.WhisparrSyncMonitorSceneData, Wire.WhisparrSyncMonitorSceneResponses>
  | On<"POST", Wire.WhisparrSyncUnmonitorSceneData, Wire.WhisparrSyncUnmonitorSceneResponses>
  | On<"POST", Wire.WhisparrSyncExcludeSceneData, Wire.WhisparrSyncExcludeSceneResponses>
  | On<
      "POST",
      Wire.WhisparrSyncRemoveSceneExclusionData,
      Wire.WhisparrSyncRemoveSceneExclusionResponses
    >
  | On<"POST", Wire.WhisparrSyncSearchSceneData, Wire.WhisparrSyncSearchSceneResponses>
  | On<"POST", Wire.WhisparrSyncLinkSceneFileData, Wire.WhisparrSyncLinkSceneFileResponses>
  | On<"POST", Wire.WhisparrSyncSceneBatchData, Wire.WhisparrSyncSceneBatchResponses>
  | On<"POST", Wire.WhisparrSyncGetLibraryStatusData, Wire.WhisparrSyncGetLibraryStatusResponses>
  | On<"GET", Wire.WhisparrSyncGetSyncPreviewData, Wire.WhisparrSyncGetSyncPreviewResponses>
  | On<"POST", Wire.WhisparrSyncStartSyncPreviewData, Wire.WhisparrSyncStartSyncPreviewResponses>
  | On<"POST", Wire.WhisparrSyncStartSyncRunData, Wire.WhisparrSyncStartSyncRunResponses>
  | On<"POST", Wire.WhisparrSyncRegisterCallbackData, Wire.WhisparrSyncRegisterCallbackResponses>
  | On<"GET", Wire.WhisparrSyncGetCallbackStatusData, Wire.WhisparrSyncGetCallbackStatusResponses>;

type Segment<UrlSegment extends string> = UrlSegment extends `{${string}}` ? string : UrlSegment;

// Compared one segment at a time, because `${string}` in a template also takes a "/".
type Fits<Route extends string, Url extends string> = Route extends `${infer Head}/${infer Tail}`
  ? Url extends `${infer UrlHead}/${infer UrlTail}`
    ? Head extends Segment<UrlHead>
      ? Fits<Tail, UrlTail>
      : false
    : false
  : Url extends `${string}/${string}`
    ? false
    : Route extends Segment<Url>
      ? true
      : false;

type AnswerOn<One, M, Route extends string> = One extends {
  method: M;
  url: infer Url extends string;
  answer: infer Answer;
}
  ? Fits<Route, Url> extends true
    ? Answer
    : never
  : never;

export type Method = Operation["method"];

/** Every answer some route gives. */
export type Answer = Operation["answer"];

/**
 * What the server answers a `method` request to `route` with. `never` where it has no such route.
 *
 * For a union of routes, the answer every one of them can give. A conditional type infers that
 * intersection from a parameter position.
 */
export type AnswerOf<M extends Method, Route extends string> = (
  Route extends unknown ? (answer: AnswerOn<Operation, M, Route>) => void : never
) extends (answer: infer Every) => void
  ? Every
  : never;
