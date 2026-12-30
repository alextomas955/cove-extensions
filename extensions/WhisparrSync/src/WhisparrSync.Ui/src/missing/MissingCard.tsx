/**
 * Not Cove's video card, which takes a Cove entity and opens its page. A scene of the source has no
 * page in Cove, so the cover and the title lead to the source.
 *
 * The link never wraps the whole card, because it would swallow the selection control and the
 * verbs.
 */
import { useEffect, useRef, useState, type ReactNode, type Ref } from "react";
import {
  ArrowDown,
  Check,
  CircleAlert,
  Clock,
  ExternalLink,
  Film,
  TriangleAlert,
  User,
  X,
} from "lucide-react";
import { hueColor, StatusPill, useLightScheme } from "@cove-extensions/ui-shared";

import { removableIn, runningIn } from "../common/lib/downloads";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { InAppLink } from "../common/ui/PlaceSentence";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import {
  REMOVAL_QUESTION,
  REMOVE_DOWNLOAD,
  removeDownloadOf,
} from "../common/ui/removeDownloadCopy";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { StateChip } from "../common/ui/StateChip";
import { WorkingChip } from "../common/ui/WorkingChip";
import { VERB_LABEL, WAITING_FOR_WHISPARR, whisparrsReason } from "../common/ui/copy";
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
  NOT_RELEASED_YET,
  OPEN_THE_VIDEO,
  openInWhisparrName,
  openSceneName,
  sceneInWhisparrSuffix,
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
  type StoppedPress,
} from "./cardContent";
import type { PressCard, PressCardAnyway, RemoveDownloads } from "./useCardPresses";
import { CoverImage, type MultiSelectToggleOptions } from "@cove/runtime/components";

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

const FOCUS_RING = "focus:outline-none focus:ring-2 focus:ring-accent";

// The same height as the last row of Cove's own video card, so the cards of the two tabs line up.
const CARD_FOOTER_CLASS = "flex flex-wrap items-center gap-1 border-t border-border/50 px-2 py-1.5";

const FOOTER_CONTROL_CLASS = `h-6 w-7 items-center justify-center rounded text-secondary hover:text-accent aria-disabled:opacity-60 ${FOCUS_RING}`;

const SMALL_BUTTON_CLASS = `items-center rounded border border-border px-2 py-1 text-xs text-secondary hover:border-accent/50 hover:text-foreground aria-disabled:opacity-60 ${FOCUS_RING}`;

// The padding of the line above, its mark and the gap after the mark, so both start at its text.
const UNDER_THE_LINE = { paddingLeft: "32px", paddingRight: "10px" };

// Inline, because Cove's Tailwind never scans this bundle and emits no arbitrary width.
const CHIP_NAME_WIDTH = { maxWidth: "80px" };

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
  canResume,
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
  /** Whether the account can resume paused downloads. */
  canResume: boolean;
  setupReason: string | null;
}>) {
  const rows = deriveCardRows(card);
  const downloads = displayedDownloads(card.downloads, lastPress);
  const running = runningIn(downloads);
  const shown = running.length > 0 ? running : downloads.slice(0, 1);
  const reason = shown.find((download) => download.reason !== null)?.reason ?? null;
  const [asksToRemove, setAsksToRemove] = useState(false);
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
  const removalWasSent =
    lastPress !== undefined &&
    lastPress.press.kind !== "atRest" &&
    lastPress.press.sent === "removeDownload";
  const offersRemoval = removableIn(downloads).length > 0;
  const offeredRemoval = useRef(offersRemoval);
  // The pressed control goes with the last download. The line takes its focus and not another
  // control, because a second key press would then act on the scene.
  useEffect(() => {
    const controlWentAway = offeredRemoval.current && !offersRemoval;
    offeredRemoval.current = offersRemoval;
    if (removalWasSent && controlWentAway && document.activeElement === document.body) {
      lineBox.current?.focus({ preventScroll: true });
    }
  }, [removalWasSent, offersRemoval]);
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
      onClick={() => onPress(verb, card)}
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
          <Cover coverUrl={card.coverUrl} title={card.title} />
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
      {reason !== null && <DownloadReason reason={reason} />}
      <div ref={lineBox} tabIndex={-1} className="focus:outline-none">
        <OutcomeLine outcome={line} className={line === null ? undefined : "px-2.5 pb-2"} />
      </div>
      {stopped === null ? null : (
        <StoppedActions
          stopped={stopped}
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
              onClick={() => setAsksToRemove(true)}
            />
          )}
        </div>
        {/* One item, so a narrow card wraps all of them and never one alone. */}
        <div className="ml-auto flex shrink-0 items-center">
          {card.state === "excluded" ? (
            action("removeExclusion", exclusionOfSceneSuffix(card.title))
          ) : (
            <>
              {action(toggle, sceneInWhisparrSuffix(card.title), monitorControl)}
              {action("search", searchSceneSuffix(card.title), searchControl)}
              {action("exclude", sceneInWhisparrSuffix(card.title))}
            </>
          )}
          {card.whisparrUrl === null ? null : (
            <a
              href={card.whisparrUrl}
              target="_blank"
              rel="noreferrer"
              aria-label={openInWhisparrName(card.title)}
              title={openInWhisparrName(card.title)}
              className={`inline-flex ${FOOTER_CONTROL_CLASS}`}
            >
              <ExternalLink className="h-4 w-4" aria-hidden="true" />
            </a>
          )}
        </div>
      </div>
      {asksToRemove && (
        <PortaledConfirm
          label={REMOVE_DOWNLOAD}
          title={removeDownloadOf(card.title)}
          message={REMOVAL_QUESTION}
          destructive
          onConfirm={() => {
            setAsksToRemove(false);
            onRemoveDownloads(card);
          }}
          onCancel={() => setAsksToRemove(false)}
        />
      )}
    </article>
  );
}

function RemoveGlyph({ className }: Readonly<{ className: string }>) {
  return <X className={className} aria-hidden="true" />;
}

function StoppedActions({
  stopped: { verb, video },
  title,
  reason,
  onAnyway,
}: Readonly<{
  stopped: StoppedPress;
  title: string;
  reason: string | null;
  onAnyway: () => void;
}>) {
  return (
    <div className="flex flex-wrap items-center gap-2 pb-2 text-xs" style={UNDER_THE_LINE}>
      {video === null ? null : (
        <InAppLink href={`/video/${String(video.videoId)}`}>{OPEN_THE_VIDEO}</InAppLink>
      )}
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

// The name is stated because the title does not say where the link leads. A source that named no
// address leaves the children unwrapped.
function AtTheSource({
  url,
  title,
  provider,
  hidden = false,
  className,
  mark,
  children,
}: Readonly<{
  url: string | null;
  title: string;
  provider: string;
  /** Kept out of the tab order and the accessibility tree, for a second link to one address. */
  hidden?: boolean;
  className: string;
  /** Drawn after the children, only where there is a link. */
  mark?: ReactNode;
  children: ReactNode;
}>) {
  if (url === null) {
    return children;
  }

  const name = openSceneName(title, provider);

  return (
    <a
      href={url}
      target="_blank"
      rel="noreferrer"
      aria-hidden={hidden ? "true" : undefined}
      tabIndex={hidden ? -1 : undefined}
      aria-label={hidden ? undefined : name}
      title={name}
      className={className}
    >
      {children}
      {mark}
    </a>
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

function DownloadReason({ reason }: Readonly<{ reason: string }>) {
  const light = useLightScheme();
  const text = whisparrsReason(reason);
  return (
    <p className="flex items-start gap-2 px-2.5 pb-2 text-xs text-secondary">
      <TriangleAlert
        className="mt-0.5 h-3.5 w-3.5 shrink-0"
        style={{ color: hueColor("amber", light) }}
        aria-hidden="true"
      />
      {/* The reason can hold a long path. */}
      <span className="min-w-0 line-clamp-4" style={{ overflowWrap: "anywhere" }} title={text}>
        {text}
      </span>
    </p>
  );
}

function Cover({ coverUrl, title }: Readonly<{ coverUrl: string | null; title: string }>) {
  if (coverUrl === null) {
    return (
      <div
        role="img"
        aria-label={title}
        className="flex h-full w-full items-center justify-center bg-card"
      >
        <Film className="h-8 w-8 text-muted" aria-hidden="true" />
      </div>
    );
  }

  return <CoverImage src={coverUrl} alt={title} loading="lazy" className="h-full w-full" />;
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

// In place of Cove's own `CardSelectionToggle`, which only hover reveals. Focus reveals this one
// too.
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
  const revealed = selected || selecting ? "opacity-100" : "opacity-0 group-hover:opacity-100";

  return (
    <button
      type="button"
      aria-pressed={selected}
      aria-label={selected ? deselectSceneName(title) : selectSceneName(title)}
      onClick={(event) => onToggleSelect({ range: event.shiftKey })}
      className={`absolute left-0.5 top-0.5 z-10 flex h-8 w-8 items-center justify-center rounded-md transition-opacity focus:opacity-100 ${FOCUS_RING} ${revealed}`}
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
