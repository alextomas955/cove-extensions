/**
 * Not Cove's video card, which takes a Cove entity and opens its page. A scene of the source has no
 * page in Cove, so the cover and the title lead to the source.
 *
 * The link never wraps the whole card, because it would swallow the selection control and the
 * verbs.
 */
import { useEffect, useRef, useState, type Ref, type RefObject } from "react";
import {
  ArrowDown,
  Check,
  CircleAlert,
  Clock,
  ExternalLink,
  List,
  TriangleAlert,
  User,
  X,
} from "lucide-react";
import { hueColor, StatusPill, useLightScheme } from "@cove-extensions/ui-shared";

import { removableIn, runningIn } from "../common/lib/downloads";
import { useReleaseSearchStage } from "../common/lib/useReleases";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { OwnedVideoLink } from "../common/ui/OwnedVideoLink";
import { FOCUS_RING, InAppLink } from "../common/ui/PlaceSentence";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { CHOOSE_A_RELEASE, chooseReleaseSuffix } from "../common/ui/releasesCopy";
import {
  REMOVAL_QUESTION,
  REMOVE_DOWNLOAD,
  removeDownloadOf,
} from "../common/ui/removeDownloadCopy";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { AtTheSource, SceneCover } from "../common/ui/SceneAtSource";
import { StateChip } from "../common/ui/StateChip";
import { WorkingChip } from "../common/ui/WorkingChip";
import { VERB_LABEL, WAITING_FOR_WHISPARR, WAITING_HREF, whisparrsReason } from "../common/ui/copy";
import type {
  MissingBulkVerb,
  MissingCard as MissingCardView,
  MissingPerformerChip,
  SceneDownload,
  WhisparrEntityState,
} from "../wire";
import {
  anyway,
  deselectSceneName,
  downloadLine,
  downloadsLine,
  exclusionOfSceneSuffix,
  missingExcludeConfirmation,
  NOT_RELEASED_YET,
  openInWhisparrName,
  REVIEW_DOWNLOAD,
  reviewDownloadSuffix,
  sceneInWhisparrSuffix,
  scenesQuestionTitle,
  searchSceneSuffix,
  selectSceneName,
} from "./missingCopy";
import {
  cardPressLine,
  deriveCardRows,
  displayedDownloads,
  displayedState,
  DOWNLOAD_VARIANT,
  monitorToggleVerb,
  overflowChipCount,
  stoppedPress,
  visiblePerformerChips,
  type CardMetaRow,
  type CardPress,
  type StoppableVerb,
} from "./cardContent";
import type { CardReleases, ChooseRelease } from "./releaseChoice";
import type { PressCard, PressCardAnyway, RemoveDownloads } from "./useCardPresses";
import type { MultiSelectToggleOptions } from "@cove/runtime/components";

// `rounded` and not `rounded-xl`: Cove's glass style declares a `border` shorthand on
// `.rounded-xl.border.border-border`, which resets the border colour and the shadow.
const CARD_CLASS =
  "video-card group relative flex h-full flex-col overflow-hidden rounded border bg-card text-left";

// A ring is a box shadow, so it survives a later rule for the border colour.
const SELECTED_CLASS = "border-accent ring-2 ring-accent";

// Reserves the cover's space before the image arrives.
const CARD_MEDIA_CLASS = "card-media relative aspect-video overflow-hidden bg-black";

const CARD_BODY_CLASS =
  "card-body px-2.5 pt-2 pb-2 border-t border-border/50 flex-1 flex flex-col gap-1.5 min-h-0";

const CARD_TITLE_CLASS =
  "card-title font-semibold text-foreground group-hover:text-accent transition-colors leading-snug";

const CARD_META_CLASS = "mt-1 flex flex-wrap items-center gap-x-2 gap-y-0.5 text-[11px] text-muted";

// The same height as the last row of Cove's own video card, so the cards of the two tabs line up.
const CARD_FOOTER_CLASS = "flex flex-wrap items-center gap-1 border-t border-border/50 px-2 py-1.5";

// On a phone as large as a finger needs, and smaller again where two cards share the width.
const FOOTER_CONTROL_CLASS = `h-11 w-11 min-w-0 items-center justify-center rounded px-1.5 text-secondary hover:text-accent aria-disabled:opacity-60 sm:h-6 sm:w-auto ${FOCUS_RING}`;

// The words stand on the card only on a phone, where no hover names a glyph.
const WORDED_CONTROL_CLASS = `ml-auto h-11 min-w-0 items-center justify-center gap-1 whitespace-nowrap rounded px-1 text-xs text-secondary hover:text-accent aria-disabled:opacity-60 sm:hidden ${FOCUS_RING}`;

const SMALL_BUTTON_CLASS = `min-h-11 items-center rounded border border-border px-2 py-1 text-xs text-secondary hover:border-accent/50 hover:text-foreground aria-disabled:opacity-60 sm:min-h-0 ${FOCUS_RING}`;

// The padding of the line above, its mark and the gap after the mark, so both start at its text.
const UNDER_THE_LINE = { paddingLeft: "32px", paddingRight: "10px" };

// Inline, because Cove's Tailwind never scans this bundle and emits no arbitrary width.
const CHIP_NAME_WIDTH = { maxWidth: "80px" };

/**
 * The pressed control goes with the last download. The line takes its focus and not another control,
 * because a second key press would then act on the scene.
 */
function useFocusAfterRemoval(
  line: RefObject<HTMLElement | null>,
  lastPress: CardPress | undefined,
  offersRemoval: boolean,
) {
  const removalWasSent =
    lastPress !== undefined &&
    lastPress.press.kind !== "atRest" &&
    lastPress.press.sent === "removeDownload";
  const offeredRemoval = useRef(offersRemoval);
  useEffect(() => {
    const controlWentAway = offeredRemoval.current && !offersRemoval;
    offeredRemoval.current = offersRemoval;
    if (removalWasSent && controlWentAway && document.activeElement === document.body) {
      line.current?.focus({ preventScroll: true });
    }
  }, [line, removalWasSent, offersRemoval]);
}

export function MissingCard({
  card,
  provider,
  selected,
  selecting,
  onToggleSelect,
  lastPress,
  inARun,
  onPress,
  onPressAnyway,
  onRemoveDownloads,
  releasesOf,
  onChooseRelease,
  canResume,
  canReviewDownloads,
  setupReason,
}: Readonly<{
  card: MissingCardView;
  provider: string;
  selected: boolean;
  /** Every card then shows its selection control, not only the hovered one. */
  selecting: boolean;
  onToggleSelect: (options?: MultiSelectToggleOptions<string>) => void;
  /** Undefined for a card with no press on record. */
  lastPress: CardPress | undefined;
  inARun: boolean;
  onPress: PressCard;
  onPressAnyway: PressCardAnyway;
  onRemoveDownloads: RemoveDownloads;
  /** The studio or the performer that the tab is about. */
  releasesOf: Pick<CardReleases, "kind" | "coveId">;
  onChooseRelease: ChooseRelease;
  /** Whether the account can resume paused downloads. */
  canResume: boolean;
  /** Whether the account can open the list of the downloads that wait for the user. */
  canReviewDownloads: boolean;
  setupReason: string | null;
}>) {
  const rows = deriveCardRows(card);
  const downloads = displayedDownloads(card.downloads, lastPress);
  const running = runningIn(downloads);
  const shown = running.length > 0 ? running : downloads.slice(0, 1);
  const reason = shown.find((download) => download.reason !== null)?.reason ?? null;
  const [asks, setAsks] = useState<Asked | null>(null);
  const sent = lastPress?.press.kind === "inFlight" ? lastPress.press.sent : null;
  const pillState = displayedState(card.state, lastPress);
  const line = cardPressLine(lastPress, card, provider, canResume);
  const stopped = stoppedPress(lastPress, card.state);
  const monitorControl = useRef<HTMLButtonElement>(null);
  const searchControl = useRef<HTMLButtonElement>(null);
  const toggle = monitorToggleVerb(pillState, lastPress);
  const working = inARun || (sent !== null && sent !== "search");
  const removing = sent === "removeDownload";
  const lineBox = useRef<HTMLDivElement>(null);
  const offersRemoval = removableIn(downloads).length > 0;
  useFocusAfterRemoval(lineBox, lastPress, offersRemoval);
  const offersReleases = card.state !== "excluded" && !offersRemoval;
  const releaseSearch = useReleaseSearchStage({
    on: "card",
    ...releasesOf,
    providerSceneId: card.providerSceneId,
  });
  const choosing = {
    title: card.title,
    stage: releaseSearch,
    reason: setupReason ?? (removing || inARun ? WAITING_FOR_WHISPARR : null),
  };
  const action = (verb: MissingBulkVerb, nameSuffix: string, control?: Ref<HTMLButtonElement>) => (
    <DisabledControl
      ref={control}
      name={VERB_LABEL[verb]}
      nameSuffix={nameSuffix}
      glyph={VERB_GLYPH[verb]}
      glyphOnly
      variant="plain"
      busy={sent === verb}
      reason={setupReason ?? (sent === verb || removing || inARun ? WAITING_FOR_WHISPARR : null)}
      className={FOOTER_CONTROL_CLASS}
      onClick={() => (verb === "exclude" ? setAsks(verb) : onPress(verb, card))}
    />
  );

  return (
    <article className={`${CARD_CLASS} ${selected ? SELECTED_CLASS : "border-border"}`}>
      <div className={CARD_MEDIA_CLASS}>
        {/* The title leads to the same address, so the cover is no second stop for the keyboard. */}
        <AtTheSource
          url={card.sceneUrl}
          title={card.title}
          provider={provider}
          hidden
          className="block h-full w-full"
        >
          <SceneCover coverUrl={card.coverUrl} title={card.title} />
        </AtTheSource>
        <SelectionToggle
          title={card.title}
          selected={selected}
          selecting={selecting}
          onToggleSelect={onToggleSelect}
        />
      </div>
      <div className={CARD_BODY_CLASS}>
        <div>
          <h3 className={CARD_TITLE_CLASS}>
            <AtTheSource
              url={card.sceneUrl}
              title={card.title}
              provider={provider}
              className={`flex items-start gap-1.5 ${FOCUS_RING}`}
              mark={
                <ExternalLink className="mt-1 h-3 w-3 shrink-0 text-muted" aria-hidden="true" />
              }
            >
              <span className="min-w-0 line-clamp-2">{card.title}</span>
            </AtTheSource>
          </h3>
          {rows.meta === null ? null : <CardMeta meta={rows.meta} />}
        </div>
        {rows.performers === null ? null : <PerformerChips performers={rows.performers} />}
        {rows.description === null ? null : (
          <p className="text-xs text-secondary line-clamp-2 leading-snug">{rows.description}</p>
        )}
      </div>
      {/* Above the footer, so the footers of a row line up. */}
      <DownloadProblem
        reason={reason}
        canReview={canReviewDownloads && downloads.some((download) => download.needsADecision)}
        title={card.title}
      />
      <div ref={lineBox} tabIndex={-1} className="focus:outline-none">
        <OutcomeLine
          outcome={line}
          nameLink={stopped?.video && <OwnedVideoLink video={stopped.video} />}
          className={line === null ? undefined : "px-2.5 pb-2"}
        />
      </div>
      {stopped === null ? null : (
        <StoppedActions
          verb={stopped.verb}
          title={card.title}
          reason={setupReason ?? (inARun ? WAITING_FOR_WHISPARR : null)}
          onAnyway={() => {
            // The pressed control leaves the card, which would drop the keyboard's place.
            (stopped.verb === "search" ? searchControl : monitorControl).current?.focus();
            onPressAnyway(stopped.verb, card);
          }}
        />
      )}
      <div className={CARD_FOOTER_CLASS}>
        <div className="flex min-w-0 items-center">
          <CardPill working={working} state={pillState} downloads={shown} />
          {offersRemoval && (
            <DisabledControl
              name={removeDownloadOf(card.title)}
              glyph={RemoveGlyph}
              glyphOnly
              variant="plain"
              busy={removing}
              // Also during a search: its answer would take the place of the removal on this card, and
              // what it finds can be downloaded.
              reason={setupReason ?? (working || sent !== null ? WAITING_FOR_WHISPARR : null)}
              className={FOOTER_CONTROL_CLASS}
              onClick={() => setAsks("removeDownload")}
            />
          )}
        </div>
        {offersReleases && (
          <ChooseReleaseControl
            {...choosing}
            worded
            onChoose={() => onChooseRelease(card, lineBox)}
          />
        )}
        {/* One item, so a narrow card wraps all of them and never one alone. */}
        <div className="ml-auto flex min-w-0 items-center">
          {card.state === "excluded" ? (
            action("removeExclusion", exclusionOfSceneSuffix(card.title))
          ) : (
            <>
              {action(toggle, sceneInWhisparrSuffix(card.title), monitorControl)}
              {action("search", searchSceneSuffix(card.title), searchControl)}
              {offersReleases && (
                <span className="hidden sm:flex">
                  <ChooseReleaseControl
                    {...choosing}
                    worded={false}
                    onChoose={() => onChooseRelease(card, lineBox)}
                  />
                </span>
              )}
            </>
          )}
          <OpenInWhisparr url={card.whisparrUrl} title={card.title} />
          {card.state !== "excluded" && action("exclude", sceneInWhisparrSuffix(card.title))}
        </div>
      </div>
      {asks !== null && (
        <CardQuestion
          asks={asks}
          title={card.title}
          onClose={() => setAsks(null)}
          onExclude={() => onPress("exclude", card)}
          onRemoveDownloads={() => onRemoveDownloads(card)}
        />
      )}
    </article>
  );
}

function OpenInWhisparr({ url, title }: Readonly<{ url: string | null; title: string }>) {
  if (url === null) return null;
  return (
    <a
      href={url}
      target="_blank"
      rel="noreferrer"
      aria-label={openInWhisparrName(title)}
      title={openInWhisparrName(title)}
      className={`inline-flex ${FOOTER_CONTROL_CLASS}`}
    >
      <ExternalLink className="h-4 w-4" aria-hidden="true" />
    </a>
  );
}

type Asked = "removeDownload" | "exclude";

function CardQuestion({
  asks,
  title,
  onClose,
  onExclude,
  onRemoveDownloads,
}: Readonly<{
  asks: Asked;
  title: string;
  onClose: () => void;
  onExclude: () => void;
  onRemoveDownloads: () => void;
}>) {
  const question =
    asks === "exclude"
      ? {
          label: VERB_LABEL.exclude,
          title: scenesQuestionTitle("exclude", 1),
          text: missingExcludeConfirmation(1),
          destructive: false,
          confirmed: onExclude,
        }
      : {
          label: REMOVE_DOWNLOAD,
          title: REMOVE_DOWNLOAD,
          text: REMOVAL_QUESTION,
          destructive: true,
          confirmed: onRemoveDownloads,
        };
  return (
    <PortaledConfirm
      label={question.label}
      title={question.title}
      message={`${title}\n\n${question.text}`}
      destructive={question.destructive}
      onConfirm={() => {
        onClose();
        question.confirmed();
      }}
      onCancel={onClose}
    />
  );
}

function RemoveGlyph({ className }: Readonly<{ className: string }>) {
  return <X className={className} aria-hidden="true" />;
}

function ChooseReleaseControl({
  title,
  stage,
  reason,
  worded,
  onChoose,
}: Readonly<{
  title: string;
  /** Of a search for its releases. Null where none is under way. */
  stage: ReturnType<typeof useReleaseSearchStage>;
  reason: string | null;
  worded: boolean;
  onChoose: () => void;
}>) {
  return (
    <DisabledControl
      name={CHOOSE_A_RELEASE}
      nameSuffix={chooseReleaseSuffix(title, stage)}
      glyph={ReleasesGlyph}
      glyphOnly={!worded}
      variant="plain"
      busy={stage !== null}
      reason={reason}
      className={worded ? WORDED_CONTROL_CLASS : FOOTER_CONTROL_CLASS}
      onClick={onChoose}
    />
  );
}

function ReleasesGlyph({ className }: Readonly<{ className: string }>) {
  return <List className={className} aria-hidden="true" />;
}

function StoppedActions({
  verb,
  title,
  reason,
  onAnyway,
}: Readonly<{
  verb: StoppableVerb;
  title: string;
  reason: string | null;
  onAnyway: () => void;
}>) {
  return (
    <div className="flex flex-wrap items-center gap-2 pb-2 text-xs" style={UNDER_THE_LINE}>
      <DisabledControl
        name={anyway(verb)}
        nameSuffix={verb === "search" ? searchSceneSuffix(title) : sceneInWhisparrSuffix(title)}
        variant="plain"
        reason={reason}
        className={SMALL_BUTTON_CLASS}
        onClick={onAnyway}
      />
    </div>
  );
}

function CardMeta({ meta }: Readonly<{ meta: CardMetaRow }>) {
  return (
    <div className={CARD_META_CLASS}>
      {meta.releaseDate === null ? null : <span>{meta.releaseDate}</span>}
      {meta.notReleasedYet && (
        <span className="inline-flex items-center gap-1 whitespace-nowrap text-secondary">
          <Clock className="h-3 w-3 shrink-0" aria-hidden="true" />
          {NOT_RELEASED_YET}
        </span>
      )}
      {meta.studioName === null ? null : <span className="truncate">{meta.studioName}</span>}
    </div>
  );
}

function CardPill({
  working,
  state,
  downloads,
}: Readonly<{
  working: boolean;
  state: WhisparrEntityState;
  downloads: readonly SceneDownload[];
}>) {
  if (working) return <WorkingChip />;
  if (downloads.length > 1) {
    return (
      <StatusPill variant="accent" icon={<ArrowDown className="h-3.5 w-3.5" aria-hidden="true" />}>
        {downloadsLine(downloads.length)}
      </StatusPill>
    );
  }
  const download = downloads.at(0);
  return download === undefined ? (
    <StateChip state={state} />
  ) : (
    <DownloadPill download={download} />
  );
}

function DownloadPill({ download }: Readonly<{ download: SceneDownload }>) {
  const variant = DOWNLOAD_VARIANT[download.stage];
  const Icon = variant === "accent" ? ArrowDown : CircleAlert;
  return (
    <StatusPill variant={variant} icon={<Icon className="h-3.5 w-3.5" aria-hidden="true" />}>
      {downloadLine(download)}
    </StatusPill>
  );
}

function DownloadProblem({
  reason,
  canReview,
  title,
}: Readonly<{ reason: string | null; canReview: boolean; title: string }>) {
  const light = useLightScheme();
  const text = reason === null ? null : whisparrsReason(reason);
  if (text === null && !canReview) return null;
  return (
    <div className="flex items-start gap-2 px-2.5 pb-2 text-xs text-secondary">
      <TriangleAlert
        className="mt-0.5 h-3.5 w-3.5 shrink-0"
        style={{ color: hueColor("amber", light) }}
        aria-hidden="true"
      />
      <div className="min-w-0 space-y-1">
        {/* The reason can hold a long path. */}
        {text !== null && (
          <p className="line-clamp-4" style={{ overflowWrap: "anywhere" }} title={text}>
            {text}
          </p>
        )}
        {canReview && (
          <p>
            <InAppLink href={WAITING_HREF}>
              {REVIEW_DOWNLOAD}
              <span className="sr-only"> {reviewDownloadSuffix(title)}</span>
            </InAppLink>
          </p>
        )}
      </div>
    </div>
  );
}

// A performer of the source has no Cove id, so a chip has no page to lead to.
function PerformerChips({ performers }: Readonly<{ performers: readonly MissingPerformerChip[] }>) {
  const overflow = overflowChipCount(performers);

  return (
    <div className="flex flex-wrap items-center gap-1.5 overflow-hidden">
      {visiblePerformerChips(performers).map((performer) => (
        <span
          key={performer.providerPerformerId}
          className="performer-badge flex min-w-0 items-center gap-1 rounded-full border border-border bg-surface px-1.5 py-0.5"
        >
          <User className="h-3.5 w-3.5 flex-shrink-0 text-muted" aria-hidden="true" />
          <span className="truncate text-[10px] text-secondary" style={CHIP_NAME_WIDTH}>
            {performer.name}
          </span>
        </span>
      ))}
      {overflow === 0 ? null : <span className="text-[10px] text-muted">+{overflow}</span>}
    </div>
  );
}

// In place of Cove's own `CardSelectionToggle`, which only hover reveals. The focus and a touch screen
// reveal this one too.
function SelectionToggle({
  title,
  selected,
  selecting,
  onToggleSelect,
}: Readonly<{
  title: string;
  selected: boolean;
  selecting: boolean;
  onToggleSelect: (options?: MultiSelectToggleOptions<string>) => void;
}>) {
  const revealed =
    selected || selecting
      ? "opacity-100"
      : "opacity-0 group-hover:opacity-100 [@media(hover:none)]:opacity-100";

  return (
    <button
      type="button"
      aria-pressed={selected}
      aria-label={selected ? deselectSceneName(title) : selectSceneName(title)}
      onClick={(event) => onToggleSelect({ range: event.shiftKey })}
      className={`absolute left-0.5 top-0.5 z-10 flex h-11 w-11 items-center justify-center rounded-md transition-opacity focus:opacity-100 sm:h-8 sm:w-8 ${FOCUS_RING} ${revealed}`}
    >
      <span
        className={`flex h-4 w-4 items-center justify-center rounded border ${
          selected ? "border-accent bg-accent text-white" : "border-border bg-card"
        }`}
      >
        {selected ? <Check className="h-3 w-3" aria-hidden="true" /> : null}
      </span>
    </button>
  );
}
