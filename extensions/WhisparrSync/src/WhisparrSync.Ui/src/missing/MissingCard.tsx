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
import { Check, ExternalLink, ImageOff, User } from "lucide-react";
import { Spinner, StatusText, type StatusKind } from "@cove-extensions/ui-shared";

import type { RowIcon } from "../common/ui/ChoiceOverlay";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { SettingsPathSentence } from "../common/ui/SettingsPathSentence";
import { StateChip } from "../common/ui/StateChip";
import { WorkingChip } from "../common/ui/WorkingChip";
import {
  CARD_MONITOR,
  CARD_SEARCH,
  CARD_UNMONITOR,
  downloadLine,
  MISSING_DESELECT_SCENE,
  MISSING_SELECT_SCENE,
  monitorSceneName,
  nameWithReason,
  openInWhisparrName,
  openSceneName,
  searchSceneName,
  unmonitorSceneName,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import type {
  MissingCard as MissingCardView,
  MissingPerformerChip,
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
  type CardRows,
} from "./missingCardLogic";
// Type-only, so it is erased at build and adds no runtime import of the host barrel. A wrong
// export name in a runtime import throws at bundle load; an erased type cannot reach load.
import type { MultiSelectToggleOptions } from "@cove/runtime/components";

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

const ACTION_CLASS = `inline-flex h-7 shrink-0 items-center gap-1 rounded-md border border-border px-2 text-xs text-secondary transition-colors hover:border-accent hover:text-foreground ${FOCUS_RING} disabled:cursor-not-allowed disabled:opacity-60`;
const GLYPH_CLASS = "h-3.5 w-3.5";

// A stage that needs the reader to act stands out from one that is still moving along.
const DOWNLOAD_KIND: Record<SceneDownloadStage, StatusKind> = {
  queued: "muted",
  downloading: "muted",
  paused: "muted",
  pending: "muted",
  waitingToImport: "muted",
  importing: "muted",
  downloaded: "muted",
  importBlocked: "warning",
  warning: "warning",
  downloadFailed: "error",
  importFailed: "error",
};

// Inline because the host's Tailwind JIT never scans this bundle, so an arbitrary-value width
// class would contribute no declaration at all.
const CHIP_NAME_WIDTH = { maxWidth: "80px" };

export function MissingCard({
  card,
  selected,
  selecting,
  onToggleSelect,
  action = CARD_ACTION_AT_REST,
  onMonitor,
  onUnmonitor,
  onSearch,
  inARun,
  setupReason,
}: Readonly<{
  card: MissingCardView;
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
        <AtTheSource
          url={card.sceneUrl}
          title={card.title}
          className={`block h-full w-full ${FOCUS_RING}`}
        >
          <Cover coverUrl={card.coverUrl} title={card.title} />
        </AtTheSource>
        <SelectionToggle
          selected={selected}
          selecting={selecting}
          onToggleSelect={onToggleSelect}
        />
      </div>
      <div className={CARD_BODY_CLASS}>
        <h3 className={CARD_TITLE_CLASS} title={card.title}>
          <AtTheSource url={card.sceneUrl} title={card.title} className={FOCUS_RING}>
            {card.title}
          </AtTheSource>
        </h3>
        <CardBodyRows rows={rows} />
        <div className="mt-auto flex flex-wrap items-center justify-between gap-2 pt-1">
          {working ? <WorkingChip /> : <StateChip state={pillState} />}
          <div className="flex shrink-0 items-center gap-1.5">
            {card.whisparrUrl == null ? null : (
              <a
                href={card.whisparrUrl}
                target="_blank"
                rel="noreferrer"
                aria-label={openInWhisparrName(card.title)}
                title={openInWhisparrName(card.title)}
                className={ACTION_CLASS}
              >
                <ExternalLink className={GLYPH_CLASS} aria-hidden="true" />
              </a>
            )}
            {toggle === "monitor" ? (
              <CardAction
                label={CARD_MONITOR}
                name={monitorSceneName(card.title)}
                glyph={VERB_GLYPH.monitor}
                waiting={action.inFlight === "monitor"}
                inARun={inARun}
                setupReason={setupReason}
                onPress={() => {
                  onMonitor(card.providerSceneId);
                }}
              />
            ) : (
              <CardAction
                label={CARD_UNMONITOR}
                name={unmonitorSceneName(card.title)}
                glyph={VERB_GLYPH.unmonitor}
                waiting={action.inFlight === "unmonitor"}
                inARun={inARun}
                setupReason={setupReason}
                onPress={() => {
                  onUnmonitor(card.providerSceneId);
                }}
              />
            )}
            <CardAction
              label={CARD_SEARCH}
              name={searchSceneName(card.title)}
              glyph={VERB_GLYPH.search}
              waiting={action.inFlight === "search"}
              inARun={inARun}
              setupReason={setupReason}
              onPress={() => {
                onSearch(card.providerSceneId);
              }}
            />
          </div>
        </div>
        {card.download == null ? null : (
          <p>
            <StatusText kind={DOWNLOAD_KIND[card.download.stage]}>
              {downloadLine(card.download)}
            </StatusText>
          </p>
        )}
        {/* Mounted before any answer, so a screen reader announces the answer when it arrives. */}
        <p role="status" aria-live="polite" className={line === null ? undefined : "mt-1"}>
          {line === null ? null : (
            <StatusText kind={line.kind}>
              <SettingsPathSentence sentence={line.sentence} />
            </StatusText>
          )}
        </p>
      </div>
    </article>
  );
}

// A real anchor, so middle-click, ctrl-click and open-in-a-new-tab all work. The name is stated
// because the cover carries no text and the title does not say that following it leaves Cove. A
// source that named no address leaves the children unwrapped.
function AtTheSource({
  url,
  title,
  className,
  children,
}: Readonly<{
  url: string | null;
  title: string;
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
      aria-label={openSceneName(title)}
      className={className}
    >
      {children}
    </a>
  );
}

// The name is stated rather than taken from the label, so it carries the scene's title and tells
// one card's control from the next. It starts with the label, so a reader who speaks the visible
// word reaches it. While it is unavailable the name carries the reason, for a reader who cannot
// see the spinner or the hover text.
function CardAction({
  label,
  name,
  glyph: Glyph,
  waiting,
  inARun,
  setupReason,
  onPress,
}: Readonly<{
  label: string;
  name: string;
  glyph: RowIcon;
  /** This verb's own press is waiting on Whisparr. */
  waiting: boolean;
  /** A run this browser started is still working through the scene. */
  inARun: boolean;
  setupReason: string | null;
  onPress: () => void;
}>) {
  const reason = setupReason ?? (waiting || inARun ? WAITING_FOR_WHISPARR : null);
  return (
    <button
      type="button"
      aria-label={reason === null ? name : nameWithReason(name, reason)}
      title={reason ?? name}
      disabled={reason !== null}
      onClick={onPress}
      className={ACTION_CLASS}
    >
      {waiting ? <Spinner className={GLYPH_CLASS} /> : <Glyph className={GLYPH_CLASS} />}
      {label}
    </button>
  );
}

function CardBodyRows({ rows }: Readonly<{ rows: CardRows }>) {
  return (
    <>
      {rows.meta === null ? null : (
        <div className={CARD_META_CLASS}>
          {rows.meta.releaseDate === null ? null : <span>{rows.meta.releaseDate}</span>}
          {rows.meta.studioName === null ? null : (
            <span className="truncate">{rows.meta.studioName}</span>
          )}
        </div>
      )}
      {rows.performers === null ? null : <PerformerChips performers={rows.performers} />}
      {rows.description === null ? null : (
        <p className="text-xs text-secondary line-clamp-2 leading-snug">{rows.description}</p>
      )}
      {rows.counts === null ? null : <p className="text-xs text-muted">{rows.counts}</p>}
    </>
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
        <ImageOff className="h-8 w-8 text-muted" aria-hidden="true" />
      </div>
    );
  }

  return <img src={coverUrl} alt={title} loading="lazy" className="h-full w-full object-cover" />;
}

// A provider performer carries no Cove id, so there is no page for a chip to lead to. The
// no-picture fallback is the glyph Cove's own performer badge falls back to.
function PerformerChips({ performers }: Readonly<{ performers: readonly MissingPerformerChip[] }>) {
  const overflow = overflowChipCount(performers);

  return (
    <div className="flex flex-wrap items-center gap-1">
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
          <span className="truncate text-xs text-secondary" style={CHIP_NAME_WIDTH}>
            {performer.name}
          </span>
        </span>
      ))}
      {overflow === 0 ? null : <span className="text-xs text-muted">+{overflow}</span>}
    </div>
  );
}

// Cove's own control is revealed on hover alone, so the focus state reveals it too for a reader
// who never hovers.
function SelectionToggle({
  selected,
  selecting,
  onToggleSelect,
}: Readonly<{
  selected: boolean;
  selecting: boolean;
  onToggleSelect: (options?: MultiSelectToggleOptions<string>) => void;
}>) {
  const revealed = selected || selecting ? "opacity-100" : "opacity-0 group-hover:opacity-100";

  return (
    <button
      type="button"
      aria-pressed={selected}
      aria-label={selected ? MISSING_DESELECT_SCENE : MISSING_SELECT_SCENE}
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
