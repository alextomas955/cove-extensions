/**
 * Not Cove's video card, which takes a Cove entity and opens its page. A scene of the source has no
 * page in Cove, so the cover and the title lead to the source.
 *
 * The link never wraps the whole card, because it would swallow the selection control and the
 * verbs.
 */
import type { ReactNode } from "react";
import {
  ArrowDown,
  Check,
  CircleAlert,
  ExternalLink,
  Film,
  TriangleAlert,
  User,
} from "lucide-react";
import {
  hueColor,
  StatusPill,
  useLightScheme,
  type StatusPillVariant,
} from "@cove-extensions/ui-shared";

import type { RowIcon } from "../common/ui/ChoiceOverlay";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { StateChip } from "../common/ui/StateChip";
import { WorkingChip } from "../common/ui/WorkingChip";
import { VERB_LABEL, WAITING_FOR_WHISPARR, whisparrsReason } from "../common/ui/copy";
import type {
  MissingCard as MissingCardView,
  MissingPerformerChip,
  SceneDownload,
  SceneDownloadStage,
  WhisparrEntityState,
} from "../wire";
import {
  deselectSceneName,
  downloadLine,
  openInWhisparrName,
  openSceneName,
  sceneInWhisparrSuffix,
  searchSceneSuffix,
  selectSceneName,
} from "./missingCopy";
import {
  cardPressLine,
  deriveCardRows,
  displayedState,
  monitorToggleVerb,
  overflowChipCount,
  visiblePerformerChips,
  type CardMetaRow,
  type CardPress,
} from "./missingCardLogic";
import type { PressCard } from "./useCardPresses";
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
  "card-title font-semibold text-foreground line-clamp-2 group-hover:text-accent transition-colors leading-snug";

const CARD_META_CLASS = "mt-1 flex items-center gap-2 text-[11px] text-muted";

const FOCUS_RING = "focus:outline-none focus:ring-2 focus:ring-accent";

// The same height as the last row of Cove's own video card, so the cards of the two tabs line up.
const CARD_FOOTER_CLASS = "flex flex-wrap items-center gap-1 border-t border-border/50 px-2 py-1.5";

const FOOTER_CONTROL_CLASS = `h-6 w-7 items-center justify-center rounded text-secondary hover:text-accent aria-disabled:opacity-60 ${FOCUS_RING}`;

const DOWNLOAD_VARIANT: Record<SceneDownloadStage, StatusPillVariant> = {
  queued: "accent",
  downloading: "accent",
  paused: "accent",
  pending: "accent",
  waitingToImport: "accent",
  importing: "accent",
  downloaded: "accent",
  importBlocked: "amber",
  warning: "amber",
  downloadFailed: "red",
  importFailed: "red",
};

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
  setupReason: string | null;
}>) {
  const rows = deriveCardRows(card);
  const sent = lastPress?.press.kind === "inFlight" ? lastPress.press.sent : null;
  const pillState = displayedState(card.state, lastPress);
  const line = cardPressLine(lastPress, card.state);
  const toggle = monitorToggleVerb(pillState, lastPress);
  // The pill would claim the state asked for before Whisparr has answered.
  const working = inARun || sent === "monitor" || sent === "unmonitor";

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
          <h3 className={CARD_TITLE_CLASS} title={card.title}>
            <AtTheSource
              url={card.sceneUrl}
              title={card.title}
              provider={provider}
              className={FOCUS_RING}
            >
              {card.title}
            </AtTheSource>
          </h3>
          {rows.meta === null ? null : <CardMeta meta={rows.meta} />}
        </div>
        {rows.performers === null ? null : <PerformerChips performers={rows.performers} />}
        {rows.description === null ? null : (
          <p className="text-xs text-secondary line-clamp-2 leading-snug">{rows.description}</p>
        )}
      </div>
      <div className={CARD_FOOTER_CLASS}>
        <div className="mr-auto flex min-w-0">
          <CardPill working={working} state={pillState} download={card.download} />
        </div>
        <CardAction
          label={VERB_LABEL[toggle]}
          nameSuffix={sceneInWhisparrSuffix(card.title)}
          glyph={VERB_GLYPH[toggle]}
          waiting={sent === toggle}
          inARun={inARun}
          setupReason={setupReason}
          onPress={() => onPress(toggle, card.providerSceneId)}
        />
        <CardAction
          label={VERB_LABEL.search}
          nameSuffix={searchSceneSuffix(card.title)}
          glyph={VERB_GLYPH.search}
          waiting={sent === "search"}
          inARun={inARun}
          setupReason={setupReason}
          onPress={() => onPress("search", card.providerSceneId)}
        />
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
      {card.download?.reason != null && <DownloadReason reason={card.download.reason} />}
      <OutcomeLine outcome={line} className={line === null ? undefined : "px-2.5 pb-2"} />
    </article>
  );
}

// The name is stated because the cover carries no text and the title does not say that the link
// leaves Cove. A source that named no address leaves the children unwrapped.
function AtTheSource({
  url,
  title,
  provider,
  hidden = false,
  className,
  children,
}: Readonly<{
  url: string | null;
  title: string;
  provider: string;
  /** Kept out of the tab order and the accessibility tree, for a second link to one address. */
  hidden?: boolean;
  className: string;
  children: ReactNode;
}>) {
  if (url === null) {
    return children;
  }

  return (
    <a
      href={url}
      target="_blank"
      rel="noreferrer"
      aria-hidden={hidden ? "true" : undefined}
      tabIndex={hidden ? -1 : undefined}
      aria-label={hidden ? undefined : openSceneName(title, provider)}
      className={className}
    >
      {children}
    </a>
  );
}

function CardAction({
  label,
  nameSuffix,
  glyph,
  waiting,
  inARun,
  setupReason,
  onPress,
}: Readonly<{
  label: string;
  nameSuffix: string;
  glyph: RowIcon;
  waiting: boolean;
  inARun: boolean;
  setupReason: string | null;
  onPress: () => void;
}>) {
  return (
    <DisabledControl
      name={label}
      nameSuffix={nameSuffix}
      glyph={glyph}
      glyphOnly
      variant="plain"
      busy={waiting}
      reason={setupReason ?? (waiting || inARun ? WAITING_FOR_WHISPARR : null)}
      className={FOOTER_CONTROL_CLASS}
      onClick={onPress}
    />
  );
}

function CardMeta({ meta }: Readonly<{ meta: CardMetaRow }>) {
  return (
    <div className={CARD_META_CLASS}>
      {meta.releaseDate === null ? null : <span>{meta.releaseDate}</span>}
      {meta.studioName === null ? null : <span className="truncate">{meta.studioName}</span>}
    </div>
  );
}

function CardPill({
  working,
  state,
  download,
}: Readonly<{ working: boolean; state: WhisparrEntityState; download: SceneDownload | null }>) {
  if (working) return <WorkingChip />;
  return download === null ? <StateChip state={state} /> : <DownloadPill download={download} />;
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
