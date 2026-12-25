/**
 * One catalogue scene the library does not hold.
 *
 * Hand-built on the host's own utility classes. The host's video card takes a Cove entity and
 * navigates to that entity's page, and a provider scene has no page in Cove, so the cover and the
 * title lead out to the source instead.
 *
 * The link is scoped to those two and never wraps the card: the card holds a selection control
 * and two verbs, and a target around all of it would swallow them.
 *
 * The cover is fetched by the browser straight from the provider's address. Nothing is proxied
 * and nothing is stored.
 */
import type { ReactNode } from "react";
import { ArrowDown, Check, CircleAlert, ExternalLink, Film, User } from "lucide-react";
import { StatusPill, type StatusPillVariant } from "@cove-extensions/ui-shared";

import type { RowIcon } from "../common/ui/ChoiceOverlay";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { StateChip } from "../common/ui/StateChip";
import { WorkingChip } from "../common/ui/WorkingChip";
import {
  deselectSceneName,
  downloadLine,
  openInWhisparrName,
  openSceneName,
  sceneInWhisparrSuffix,
  searchSceneSuffix,
  selectSceneName,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import type {
  MissingCard as MissingCardView,
  MissingPerformerChip,
  SceneDownload,
  SceneDownloadStage,
} from "../wire";
import {
  CARD_ACTION_AT_REST,
  cardActionLine,
  deriveCardRows,
  displayedState,
  monitorToggleVerb,
  overflowChipCount,
  visiblePerformerChips,
  type CardActionState,
  type CardMetaRow,
} from "./missingCardLogic";
import { CoverImage, type MultiSelectToggleOptions } from "@cove/runtime/components";

// `rounded` and not `rounded-xl`: under the glass component style the host declares a `border`
// shorthand on `.rounded-xl.border.border-border`, which resets border colour and box shadow.
const CARD_CLASS =
  "video-card group relative flex h-full flex-col overflow-hidden rounded border border-border bg-card text-left";

// Selection is carried by a ring, which is a box shadow, so it survives any redeclaration of the
// border colour.
const CARD_SELECTED_CLASS =
  "video-card group relative flex h-full flex-col overflow-hidden rounded border border-accent bg-card text-left ring-2 ring-accent";

// Reserves the cover's space before the image arrives.
const CARD_MEDIA_CLASS = "card-media relative aspect-video overflow-hidden bg-black";

const CARD_BODY_CLASS =
  "card-body px-2.5 pt-2 pb-2 border-t border-border/50 flex-1 flex flex-col gap-1.5 min-h-0";

const CARD_TITLE_CLASS =
  "card-title font-semibold text-foreground line-clamp-2 group-hover:text-accent transition-colors leading-snug";

const CARD_META_CLASS = "mt-1 flex items-center gap-2 text-[11px] text-muted";

const FOCUS_RING = "focus:outline-none focus:ring-2 focus:ring-accent";

// The row Cove's own video card ends on, at the same height, so the cards of the two tabs line up.
const CARD_FOOTER_CLASS = "flex flex-wrap items-center gap-1 border-t border-border/50 px-2 py-1.5";

const FOOTER_CONTROL_CLASS = `h-6 w-7 items-center justify-center rounded text-secondary hover:text-accent aria-disabled:opacity-60 ${FOCUS_RING}`;

// A stage that needs the reader to act stands out from one that is still moving along.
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

// Inline because the host's Tailwind JIT never scans this bundle, so an arbitrary-value width
// class would contribute no declaration at all.
const CHIP_NAME_WIDTH = { maxWidth: "80px" };

export function MissingCard({
  card,
  provider,
  selected,
  selecting,
  onToggleSelect,
  action = CARD_ACTION_AT_REST,
  onMonitor,
  onUnmonitor,
  onSearch,
  inARun,
  setupReason,
  coveLinks,
}: Readonly<{
  card: MissingCardView;
  /** The source the page was read from, which the cover and title lead out to. */
  provider: string;
  selected: boolean;
  /** A selection is in progress, so every card shows its control rather than only the hovered one. */
  selecting: boolean;
  onToggleSelect: (options?: MultiSelectToggleOptions<string>) => void;
  /** Absent for a card with no press on record. */
  action?: CardActionState;
  /** Whether a run this browser started is still working through this scene. */
  inARun: boolean;
  /** Marks this scene wanted. */
  onMonitor: (providerSceneId: string) => void;
  /** Stops Whisparr wanting this scene. */
  onUnmonitor: (providerSceneId: string) => void;
  /** Asks Whisparr to look for this scene. */
  onSearch: (providerSceneId: string) => void;
  /** Why neither verb can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
}>) {
  const rows = deriveCardRows(card);
  const pillState = displayedState(card.state, action);
  const line = cardActionLine(action);
  const toggle = monitorToggleVerb(pillState, action);
  // The pill would claim the press's state before Whisparr has answered it.
  const working = inARun || action.inFlight === "monitor" || action.inFlight === "unmonitor";

  return (
    <article className={selected ? CARD_SELECTED_CLASS : CARD_CLASS}>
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
          {working ? (
            <WorkingChip />
          ) : card.download == null ? (
            <StateChip state={pillState} />
          ) : (
            <DownloadPill download={card.download} />
          )}
        </div>
        <CardAction
          label={VERB_LABEL[toggle]}
          nameSuffix={sceneInWhisparrSuffix(card.title)}
          glyph={VERB_GLYPH[toggle]}
          waiting={action.inFlight === toggle}
          inARun={inARun}
          setupReason={setupReason}
          onPress={() => {
            if (toggle === "monitor") onMonitor(card.providerSceneId);
            else onUnmonitor(card.providerSceneId);
          }}
        />
        <CardAction
          label={VERB_LABEL.search}
          nameSuffix={searchSceneSuffix(card.title)}
          glyph={VERB_GLYPH.search}
          waiting={action.inFlight === "search"}
          inARun={inARun}
          setupReason={setupReason}
          onPress={() => {
            onSearch(card.providerSceneId);
          }}
        />
        {card.whisparrUrl == null ? null : (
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
      <OutcomeLine
        kind={line?.kind ?? "muted"}
        sentence={line?.sentence ?? null}
        coveLinks={coveLinks}
        className={line === null ? undefined : "px-2.5 pb-2"}
      />
    </article>
  );
}

// A real anchor, so middle-click, ctrl-click and open-in-a-new-tab all work. The name is stated
// because the cover carries no text and the title does not say that following it leaves Cove. A
// source that named no address leaves the children unwrapped.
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
  /** This verb's own press is waiting on Whisparr. */
  waiting: boolean;
  /** A run this browser started is still working through the scene. */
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

function DownloadPill({ download }: Readonly<{ download: SceneDownload }>) {
  const variant = DOWNLOAD_VARIANT[download.stage];
  const Icon = variant === "accent" ? ArrowDown : CircleAlert;
  return (
    <StatusPill variant={variant} icon={<Icon className="h-3.5 w-3.5" aria-hidden="true" />}>
      {downloadLine(download)}
    </StatusPill>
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

// A provider performer carries no Cove id, so there is no page for a chip to lead to. The
// no-picture fallback is the glyph Cove's own performer badge falls back to.
function PerformerChips({ performers }: Readonly<{ performers: readonly MissingPerformerChip[] }>) {
  const overflow = overflowChipCount(performers);

  return (
    <div className="flex flex-wrap items-center gap-1.5 overflow-hidden">
      {visiblePerformerChips(performers).map((performer) => (
        <span
          key={performer.providerPerformerId}
          className="performer-badge flex min-w-0 items-center gap-1 rounded-full border border-border bg-surface px-1.5 py-0.5"
        >
          {performer.imageUrl === null ? (
            <User className="h-3.5 w-3.5 flex-shrink-0 text-muted" aria-hidden="true" />
          ) : (
            <img
              src={performer.imageUrl}
              alt=""
              loading="lazy"
              className="h-4 w-4 flex-shrink-0 rounded-full object-cover"
            />
          )}
          <span className="truncate text-[10px] text-secondary" style={CHIP_NAME_WIDTH}>
            {performer.name}
          </span>
        </span>
      ))}
      {overflow === 0 ? null : <span className="text-[10px] text-muted">+{overflow}</span>}
    </div>
  );
}

// Cove's own control is revealed on hover alone, so the focus state reveals it too for a reader
// who never hovers.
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
      onClick={(event) => {
        onToggleSelect({ range: event.shiftKey });
      }}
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
