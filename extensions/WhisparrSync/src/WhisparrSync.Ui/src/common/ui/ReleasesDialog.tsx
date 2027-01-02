/**
 * The releases that Whisparr found for one scene. Nothing is downloaded until the user picks one and
 * answers a question.
 */
import {
  useEffect,
  useLayoutEffect,
  useRef,
  useState,
  type ReactNode,
  type RefObject,
} from "react";
import { createPortal } from "react-dom";
import { ChevronDown, ChevronUp, ExternalLink } from "lucide-react";
import { EditModal } from "@cove/runtime/components";
import { Button, BUTTON_CLASS, Spinner, useOverlayKeys } from "@cove-extensions/ui-shared";

import type { FoundRelease, FoundReleasesView, RefusalKind } from "../../wire";
import { describeRefusal } from "../lib/refusal";
import {
  useReleases,
  type ReleaseSearchAsk,
  type ReleaseSearchPress,
  type ReleasesPlace,
} from "../lib/useReleases";
import { useNow } from "../lib/useNow";
import {
  CHANGE_NEEDS_USE_PERMISSION,
  mayHaveScene,
  RUN_DID_NOT_FINISH,
  setupIncompleteReason,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
  WHISPARR_REFUSED_THE_READ,
} from "./copy";
import { LineText } from "./LineText";
import { MarkedLine } from "./MarkedLine";
import { Notice, noticeTextOf, type NoticeText } from "./Notice";
import { NOTICE_TITLE_CLASS } from "./NoticeBox";
import { OwnedVideoLink } from "./OwnedVideoLink";
import { FOCUS_RING } from "./PlaceSentence";
import { ReleaseRow, ROW_BUTTON_CLASS } from "./ReleaseRow";
import { AtTheSource, SceneCover } from "./SceneAtSource";
import {
  ADD_AND_SEARCH,
  calendarDay,
  CHOOSE_A_RELEASE,
  COVE_DID_NOT_ANSWER,
  fileFigures,
  howToCheck,
  lengthOf,
  likelyMatches,
  LIST_IS_GONE,
  NO_INDEXER_ALLOWS_IT,
  NO_LONGER_IN_WHISPARR,
  NO_RELEASE_FITS,
  NO_RELEASE_FOUND,
  NOT_IN_WHISPARR_YET,
  otherReleases,
  othersAreOtherScenes,
  possibleMatches,
  releasesFound,
  SCENE_ON_EXCLUSION_LIST,
  SEARCH_AGAIN,
  SEARCH_RUNS,
  SEARCH_STOPPED,
  SEARCH_WAITS,
  searchedAgo,
  searchIsPaused,
  searchResult,
  THIS_SCENE,
  WHISPARR_DID_NOT_ANSWER,
  YOU_HAVE,
} from "./releasesCopy";

/** What the page knows of the scene before Whisparr is asked. */
export interface SceneOnPage {
  readonly title: string | null;
  readonly studio: string | null;
  /** A calendar day. */
  readonly releasedOn: string | null;
  readonly performers: readonly string[];
  readonly coverUrl: string | null;
  /** Its page at the metadata source. */
  readonly url: string | null;
}

export const UNKNOWN_SCENE: SceneOnPage = {
  title: null,
  studio: null,
  releasedOn: null,
  performers: [],
  coverUrl: null,
  url: null,
};

/** What the dialog shows under the name of the scene. */
type Stage =
  | { readonly kind: "asking" }
  | { readonly kind: "running"; readonly text: NoticeText }
  | { readonly kind: "ended"; readonly text: NoticeText }
  | { readonly kind: "notSearched"; readonly notice: SearchNotice }
  | { readonly kind: "found" };

interface SearchNotice {
  readonly text: NoticeText;
  readonly tone: "problem" | "info";
  /** Null where a new search would end the same. */
  readonly offers: { readonly label: string; readonly ask: ReleaseSearchAsk } | null;
}

const searchAgainAfter = (text: NoticeText): SearchNotice => ({
  text,
  tone: "problem",
  offers: { label: SEARCH_AGAIN, ask: "again" },
});

const notice = (text: NoticeText): SearchNotice => ({ text, tone: "problem", offers: null });

function refusedNotice(
  refusal: RefusalKind,
  on: ReleasesPlace["on"],
  canResume: boolean,
): SearchNotice {
  switch (refusal) {
    case "didNotReachWhisparr":
      return searchAgainAfter(WHISPARR_DID_NOT_ANSWER);
    case "downloadsPaused":
      return notice(searchIsPaused(canResume));
    case "whisparrHasNoEntryForScene":
      return on === "card"
        ? {
            text: NOT_IN_WHISPARR_YET,
            tone: "info",
            offers: { label: ADD_AND_SEARCH, ask: "add" },
          }
        : notice(NO_LONGER_IN_WHISPARR);
    case "sceneIsExcluded":
      return {
        text: SCENE_ON_EXCLUSION_LIST,
        tone: "problem",
        offers: { label: VERB_LABEL.removeExclusion, ask: "removeExclusion" },
      };
    default:
      return searchAgainAfter(
        noticeTextOf(
          describeRefusal({ kind: refusal }, { kind: "scene", source: null }, "read") ??
            WHISPARR_REFUSED_THE_READ,
        ),
      );
  }
}

function failedNotice(press: Extract<ReleaseSearchPress, { kind: "refused" }>): SearchNotice {
  switch (press.by) {
    case "unreachable":
      return searchAgainAfter(WHISPARR_DID_NOT_ANSWER);
    case "setup":
      return notice(noticeTextOf(setupIncompleteReason(undefined, null)));
    default:
      return notice(noticeTextOf(CHANGE_NEEDS_USE_PERMISSION));
  }
}

function stageOf(
  press: ReleaseSearchPress,
  view: FoundReleasesView | undefined,
  on: ReleasesPlace["on"],
  canResume: boolean,
): Stage {
  const notSearched = (found: SearchNotice): Stage => ({ kind: "notSearched", notice: found });
  switch (press.kind) {
    case "atRest":
    case "inFlight":
      return { kind: "asking" };
    case "unanswered":
      return notSearched(searchAgainAfter(COVE_DID_NOT_ANSWER));
    case "refused":
      return notSearched(failedNotice(press));
    case "answered":
      if (press.answer !== null && press.answer.kind !== "none") {
        return notSearched(refusedNotice(press.answer.kind, on, canResume));
      }
  }
  switch (view?.stage) {
    case undefined:
      return { kind: "asking" };
    case "waiting":
      return { kind: "running", text: SEARCH_WAITS };
    case "searching":
      return { kind: "running", text: SEARCH_RUNS };
    // A search ran or a list was there, so nothing now means that the server let go of it.
    case "none":
      return { kind: "ended", text: LIST_IS_GONE };
    case "stopped":
      return { kind: "ended", text: SEARCH_STOPPED };
    case "failed":
      return notSearched(
        view.refusal === "none"
          ? searchAgainAfter(noticeTextOf(RUN_DID_NOT_FINISH))
          : refusedNotice(view.refusal, on, canResume),
      );
    case "found":
      return view.noIndexerToAsk
        ? notSearched(searchAgainAfter(NO_INDEXER_ALLOWS_IT))
        : { kind: "found" };
  }
}

export function ReleasesDialog({
  place,
  onPage,
  provider,
  canResume,
  onSent,
  onSceneChanged,
  onClose,
  returnFocusTo,
}: Readonly<{
  place: ReleasesPlace;
  onPage: SceneOnPage;
  /** The metadata source, by its name. */
  provider: string;
  /** Whether the account can resume paused downloads. */
  canResume: boolean;
  /** Whisparr can have given a release to its download client. */
  onSent: () => void;
  /** Cove added the scene to Whisparr or removed its exclusion. */
  onSceneChanged: () => void;
  onClose: () => void;
  /** Gets the focus where the control that opened the dialog is gone, as it is once a download shows. */
  returnFocusTo: RefObject<HTMLElement | null>;
}>) {
  const { view, press, search } = useReleases(place, onSceneChanged);
  const now = useNow();
  const dialog = useRef<HTMLDivElement>(null);
  const content = useRef<HTMLDivElement>(null);

  useEffect(() => search("open"), [search]);

  // Read while rendering, because Cove's modal can take the focus before any effect here runs.
  const [opener] = useState(() => document.activeElement);
  useLayoutEffect(
    () => () => {
      const target = opener?.isConnected === true ? opener : returnFocusTo.current;
      if (target instanceof HTMLElement) target.focus({ preventScroll: true });
    },
    [opener, returnFocusTo],
  );
  // Cove's modal closes on Escape and on a press outside. Not every Cove that this extension supports
  // keeps Tab inside it.
  useOverlayKeys(dialog, {
    onClose,
    nav: "dialog",
    enabled: false,
    closeOnOutsideClick: false,
    restoreFocus: false,
  });
  // A pressed control goes with the stage it belongs to, which would drop the keyboard's place.
  useEffect(() => {
    if (document.activeElement === document.body) content.current?.focus({ preventScroll: true });
  });

  const stage = stageOf(press, view, place.on, canResume);
  const scene = view?.scene ?? null;
  const title = scene?.title ?? onPage.title;
  const coverUrl = scene?.coverUrl ?? onPage.coverUrl;

  return createPortal(
    <div ref={dialog}>
      <EditModal title={CHOOSE_A_RELEASE} open onClose={onClose} maxWidthClassName="sm:max-w-4xl">
        <div ref={content} tabIndex={-1} className="space-y-4 focus:outline-none">
          <SearchedScene
            title={title ?? THIS_SCENE}
            coverUrl={coverUrl}
            onPage={onPage}
            scene={scene}
            provider={provider}
          />
          <p role="status" aria-live="polite" className="sr-only">
            {spokenOf(stage, view)}
          </p>
          <StageShown stage={stage} onAsk={search} />
          {stage.kind === "found" && view !== undefined && (
            <FoundReleases
              view={view}
              title={title}
              hasPicture={coverUrl !== null}
              place={place}
              provider={provider}
              now={now}
              canResume={canResume}
              onSent={onSent}
              onSearchAgain={() => search("again")}
            />
          )}
        </div>
      </EditModal>
    </div>,
    document.body,
  );
}

function SearchedScene({
  title,
  coverUrl,
  onPage,
  scene,
  provider,
}: Readonly<{
  title: string;
  coverUrl: string | null;
  onPage: SceneOnPage;
  scene: FoundReleasesView["scene"];
  provider: string;
}>) {
  const source = {
    url: scene?.url ?? onPage.url,
    title,
    provider: scene?.sourceName ?? provider,
  };
  const releasedOn = scene?.releasedOn ?? onPage.releasedOn;
  const minutes = scene?.minutes ?? null;
  const figures = {
    studio: scene?.studio ?? onPage.studio,
    day: releasedOn === null ? null : calendarDay(releasedOn),
    length: minutes === null ? null : lengthOf(minutes),
  };
  const performers =
    scene === null || scene.performers.length === 0 ? onPage.performers : scene.performers;
  const file = scene?.hasFile === true ? fileFigures(scene.fileQuality, scene.fileSizeBytes) : null;

  return (
    <div className="flex items-start gap-3">
      <div className="aspect-video w-32 shrink-0 overflow-hidden rounded border border-border">
        {/* The title leads to the same address, so the picture is no second stop for the keyboard. */}
        <AtTheSource {...source} hidden className="block h-full w-full">
          <SceneCover coverUrl={coverUrl} title={title} />
        </AtTheSource>
      </div>
      <div className="min-w-0 flex-1 text-xs text-secondary">
        <h3 className="text-sm font-semibold text-foreground">
          <AtTheSource
            {...source}
            className={`inline-flex min-h-11 items-center hover:text-accent sm:min-h-0 ${FOCUS_RING}`}
          >
            <span className="min-w-0" style={{ overflowWrap: "anywhere" }}>
              {title}
              {source.url !== null && (
                <ExternalLink className="ml-1 inline h-3.5 w-3.5 text-muted" aria-hidden="true" />
              )}
            </span>
          </AtTheSource>
        </h3>
        <p className="flex flex-wrap gap-x-3">
          {Object.entries(figures).map(
            ([name, figure]) =>
              figure !== null && (
                <span key={name} className={name === "studio" ? undefined : "whitespace-nowrap"}>
                  {figure}
                </span>
              ),
          )}
        </p>
        {performers.length > 0 && <p>{performers.join(", ")}</p>}
        {file !== null && (
          <p>
            {YOU_HAVE} <span className="text-foreground">{file}</span>
          </p>
        )}
      </div>
    </div>
  );
}

function spokenOf(stage: Stage, view: FoundReleasesView | undefined): string {
  switch (stage.kind) {
    case "asking":
      return WAITING_FOR_WHISPARR;
    case "running":
    case "ended":
      return stage.text.title;
    case "notSearched":
      return stage.notice.text.title;
    case "found": {
      const releases = view?.releases ?? [];
      const count = (match: FoundRelease["match"]) =>
        releases.filter((release) => release.match === match).length;
      return releases.length === 0
        ? NO_RELEASE_FOUND.title
        : searchResult(releases.length, count("likely"), count("possible"));
    }
  }
}

function StageShown({
  stage,
  onAsk,
}: Readonly<{ stage: Stage; onAsk: (ask: ReleaseSearchAsk) => void }>) {
  switch (stage.kind) {
    case "asking":
      return <MarkedLine mark="busy" sentence={WAITING_FOR_WHISPARR} size="sm" />;
    case "running":
      return (
        <div className="flex items-start gap-2">
          <Spinner className="mt-0.5 h-4 w-4 shrink-0" />
          <StageText text={stage.text} />
        </div>
      );
    case "ended":
      return (
        <StageRow text={stage.text}>
          <Button className={ROW_BUTTON_CLASS} onClick={() => onAsk("again")}>
            {SEARCH_AGAIN}
          </Button>
        </StageRow>
      );
    case "notSearched": {
      const { text, tone, offers } = stage.notice;
      return (
        <Notice tone={tone} text={text} wide heading="h3">
          {offers !== null && (
            <Button
              variant={offers.ask === "add" ? "primary" : "ghost"}
              className={ROW_BUTTON_CLASS}
              onClick={() => onAsk(offers.ask)}
            >
              {offers.label}
            </Button>
          )}
        </Notice>
      );
    }
    case "found":
      return null;
  }
}

function StageText({ text }: Readonly<{ text: NoticeText }>) {
  return (
    <div className="min-w-0 space-y-1">
      <h3 className={NOTICE_TITLE_CLASS}>{text.title}</h3>
      {text.body === null ? null : <p className="text-sm text-secondary">{text.body}</p>}
    </div>
  );
}

function StageRow({ text, children }: Readonly<{ text: NoticeText; children: ReactNode }>) {
  return (
    <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
      <StageText text={text} />
      {children}
    </div>
  );
}

function FoundReleases({
  view,
  title,
  hasPicture,
  place,
  provider,
  now,
  canResume,
  onSent,
  onSearchAgain,
}: Readonly<{
  view: FoundReleasesView;
  title: string | null;
  hasPicture: boolean;
  place: ReleasesPlace;
  provider: string;
  now: number;
  canResume: boolean;
  onSent: () => void;
  onSearchAgain: () => void;
}>) {
  const [showsOthers, setShowsOthers] = useState(false);
  const { releases, searchedAt, libraryMayHaveScene, ownedCopy } = view;
  const searchAgain = (
    <Button variant="ghost" className={ROW_BUTTON_CLASS} onClick={onSearchAgain}>
      {SEARCH_AGAIN}
    </Button>
  );
  if (releases.length === 0) {
    return (
      <>
        <StageRow text={NO_RELEASE_FOUND}>{searchAgain}</StageRow>
        {searchedAt !== null && (
          <p className="text-xs text-secondary">{searchedAgo(searchedAt, now)}</p>
        )}
      </>
    );
  }

  const of = (match: FoundRelease["match"]) =>
    releases.filter((release) => release.match === match);
  const [likely, possible, others] = [of("likely"), of("possible"), of("other")];
  const rows = (shown: readonly FoundRelease[]) => (
    <ul className="space-y-2">
      {shown.map((release) => (
        <ReleaseRow
          key={`${view.searchId ?? ""}:${String(release.id)}`}
          release={release}
          searchId={view.searchId}
          place={place}
          scene={{
            title,
            hasFile: view.scene?.hasFile === true,
            mayBeOwned: libraryMayHaveScene,
            provider,
          }}
          now={now}
          canResume={canResume}
          onSent={onSent}
          onSearchAgain={onSearchAgain}
        />
      ))}
    </ul>
  );
  const Chevron = showsOthers ? ChevronUp : ChevronDown;
  const check = releases.some(({ pageUrl }) => pageUrl !== null)
    ? howToCheck(hasPicture, (view.scene?.minutes ?? null) !== null)
    : null;

  return (
    <>
      {libraryMayHaveScene && (
        <Notice tone="problem" text={mayHaveSceneNotice(ownedCopy, provider)} heading="h3" />
      )}
      <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
        <div className="min-w-0 text-sm text-secondary">
          {searchedAt !== null && <p>{releasesFound(releases.length, searchedAt, now)}</p>}
          {check !== null && <p>{check}</p>}
        </div>
        {searchAgain}
      </div>
      {likely.length > 0 && (
        <MatchGroup text={likelyMatches(likely.length)} count={likely.length}>
          {rows(likely)}
        </MatchGroup>
      )}
      {possible.length > 0 && (
        <MatchGroup text={possibleMatches(possible.length)} count={possible.length}>
          {rows(possible)}
        </MatchGroup>
      )}
      {likely.length + possible.length === 0 && <StageText text={NO_RELEASE_FITS} />}
      {others.length > 0 && (
        <section className="space-y-2">
          <div>
            <button
              type="button"
              className={`flex w-full justify-center ${BUTTON_CLASS.ghost}`}
              aria-expanded={showsOthers}
              onClick={() => setShowsOthers(!showsOthers)}
            >
              {otherReleases(others.length, showsOthers)}
              <Chevron className="h-4 w-4 shrink-0" aria-hidden="true" />
            </button>
            <p className="mt-1 text-xs text-secondary">{othersAreOtherScenes(others.length)}</p>
          </div>
          {showsOthers && rows(others)}
        </section>
      )}
    </>
  );
}

function mayHaveSceneNotice(video: FoundReleasesView["ownedCopy"], provider: string) {
  const { title, body } = noticeTextOf(mayHaveScene(video?.title ?? null, provider));
  return {
    title,
    body:
      video === null || body === null ? (
        body
      ) : (
        <LineText sentence={body} name={video.title} nameLink={<OwnedVideoLink video={video} />} />
      ),
  };
}

function MatchGroup({
  text,
  count,
  children,
}: Readonly<{
  text: { readonly title: string; readonly body: string };
  count: number;
  children: ReactNode;
}>) {
  return (
    <section className="space-y-2">
      <div>
        <h3 className={NOTICE_TITLE_CLASS}>
          {text.title} <span className="font-normal text-secondary">{count}</span>
        </h3>
        <p className="text-xs text-secondary">{text.body}</p>
      </div>
      {children}
    </section>
  );
}
