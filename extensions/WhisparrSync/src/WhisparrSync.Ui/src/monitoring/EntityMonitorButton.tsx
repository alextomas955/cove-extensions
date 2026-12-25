/**
 * The Whisparr control in a detail page's own action row, and the menu it opens.
 *
 * The host spreads its slot context as top-level props. Only the Cove id is read; the identifier
 * Whisparr is given is re-resolved on the server.
 *
 * The host's `Studio` and `Performer` types cannot be generated into this bundle's wire types, so
 * these two prop shapes are hand-declared and pinned in a test against the host source.
 */
import { useEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { Spinner } from "@cove-extensions/ui-shared";

import { useCanOpenSettings, useChangeReadiness } from "../common/lib/useSetupReadiness";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { ChoiceOverlay, type ChoiceRow, type RowIcon } from "../common/ui/ChoiceOverlay";
import {
  BULK_CLOSE,
  nameWithReason,
  OPEN_IN_WHISPARR,
  WAITING_FOR_WHISPARR,
  whisparrMonitoredName,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
  WHISPARR_NO_USABLE_ID,
  WHISPARR_NOT_CONNECTED,
  WHISPARR_NOT_MONITORED,
  WHISPARR_STATUS_UNKNOWN,
  WHISPARR_UNREAD,
} from "../common/ui/copy";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { useAnchoredTo } from "../common/ui/useAnchoredTo";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { WhisparrLogo } from "../common/ui/WhisparrLogo";
import type { EntityMonitoringView, MonitorEntityRequest } from "../wire";
import {
  controlNotice,
  monitorConfirmation,
  monitorMenu,
  monitorMenuItemKey,
  readFailedMenu,
  routeFor,
  type MenuItemFace,
  type MonitorActionRoute,
  type MonitorMenu,
  type MonitorMenuItem,
  type MonitorMenuItemKey,
  type Notice,
  type SelectableKind,
} from "./monitorMenuLogic";
import { useMonitoring } from "./useMonitoring";

/**
 * Cove's own action-row button styling, copied from the host because it cannot be imported across
 * repositories. Every class in it is one the host's source writes, so the host emits it.
 *
 * `border-border` is held out. The host's stylesheet declares that class twice, and the later rule
 * sets the `border` shorthand, which resets the colour. `border-accent` alongside it would compute
 * grey.
 */
const HERO_ACTION_BUTTON_CLASS =
  "inline-flex h-10 w-10 items-center justify-center rounded-lg border bg-card text-secondary transition-colors";

const HERO_ACTION_ENABLED_CLASS = "hover:border-accent hover:text-foreground";

// The cursor cannot come from a class. The host declares `cursor: pointer` on every button outside
// any layer, and an unlayered declaration beats every layered utility whatever its specificity.
const CURSOR_FOR_A_DEAD_CONTROL = { cursor: "not-allowed" } as const;

/** The surface an outcome is drawn on beneath the closed control, the same as the menu's own. */
const NOTICE_SURFACE_CLASS = "rounded-lg border border-border bg-surface px-3 py-2 shadow-xl";

/**
 * The glyph each item draws, read from the shared verb it carries out, so one verb keeps one glyph
 * wherever it is offered. Total by type, so an item added later fails the build rather than drawing
 * no glyph.
 */
export const MONITOR_ITEM_ICON: Record<MonitorMenuItemKey, RowIcon> = {
  "scope:futureScenes": VERB_GLYPH.monitorNewReleases,
  "scope:allScenes": VERB_GLYPH.monitorBackCatalogue,
  monitor: VERB_GLYPH.monitor,
  unmonitor: VERB_GLYPH.unmonitor,
  "secondary:addAllMissing": VERB_GLYPH.add,
  "secondary:reflectOwned": VERB_GLYPH.reflectOwned,
  "secondary:searchAllMonitored": VERB_GLYPH.search,
};

/** One row of the menu: an item carried out against the entity, or reading the entity again. */
type MenuChoice = ChoiceRow & { readonly item: MonitorMenuItem | "readAgain" };

function choiceOf(item: MonitorMenuItem): MenuChoice {
  const key = monitorMenuItemKey(item);
  return {
    key,
    label: item.label,
    icon: MONITOR_ITEM_ICON[key],
    detail: item.detail,
    reason: item.reason,
    checked: item.item === "scope" ? item.selected : undefined,
    item,
  };
}

function readAgainChoice(face: MenuItemFace): MenuChoice {
  return { key: "readAgain", ...face, icon: VERB_GLYPH.refresh, item: "readAgain" };
}

// An item expressing no scope sends none rather than a default.
function bodyFor(item: MonitorMenuItem): MonitorEntityRequest {
  return { scope: item.item === "scope" ? item.scope : null };
}

export function WhisparrStudioActions({ studio }: Readonly<{ studio: { id: number } }>) {
  return <EntityMonitorControl kind="studio" coveId={studio.id} />;
}

export function WhisparrPerformerActions({ performer }: Readonly<{ performer: { id: number } }>) {
  return <EntityMonitorControl kind="performer" coveId={performer.id} />;
}

// A read that has not answered names no state, so the control claims neither. A read answering a
// refusal carries a monitored flag of false that no instance stated. An entity Whisparr has reads
// apart from one it does not, so an add without monitoring is heard to have taken.
function controlName(view: EntityMonitoringView | null, readFailed: boolean): string {
  if (view === null) return readFailed ? WHISPARR_STATUS_UNKNOWN : WHISPARR_UNREAD;
  switch (view.refusal) {
    case "none":
      break;
    case "notConfigured":
      return WHISPARR_NOT_CONNECTED;
    // Whisparr was never asked, so its state is not unknown.
    case "noIdentityInThisNamespace":
    case "severalIdentitiesInThisNamespace":
      return WHISPARR_NO_USABLE_ID;
    default:
      return WHISPARR_STATUS_UNKNOWN;
  }
  if (view.monitored) {
    return view.scope === null ? WHISPARR_MONITORED : whisparrMonitoredName(view.scope);
  }
  return view.present === true ? WHISPARR_IN_WHISPARR_NOT_MONITORED : WHISPARR_NOT_MONITORED;
}

function EntityMonitorControl({
  kind,
  coveId,
}: Readonly<{ kind: SelectableKind; coveId: number }>) {
  const monitoring = useMonitoring(kind, coveId);
  const setupReason = useChangeReadiness();
  const coveLinks = useCanOpenSettings();
  const [open, setOpen] = useState(false);
  const [confirming, setConfirming] = useState<{
    item: MonitorMenuItem;
    route: MonitorActionRoute;
    message: string;
  } | null>(null);
  // The notice a press or an Escape away from it took off the screen. A later sentence, such as the
  // end of the job behind it, shows again. The job is still followed, so the entity is read again
  // when it ends.
  const [dismissedSentence, setDismissedSentence] = useState<string | null>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const noticeRef = useRef<HTMLDivElement>(null);

  const view = monitoring.view;
  const whisparrUrl = view?.whisparrUrl ?? null;
  const monitored = view?.monitored === true;
  const region = deriveAsyncRegionState(monitoring.read);
  const name = controlName(view, region.status === "failed");
  // The tint and the tick wait for an answer. The mark is drawn whatever the read answers.
  const showsMonitored = region.status === "content" && monitored;

  // The action or the read that follows it, so no second gesture starts before the first settles.
  const inFlight = monitoring.acting || (monitoring.read.reading && view !== null);
  // A failed read still opens, so the reason is stated on screen rather than only in a hover title
  // that a touch reader never sees.
  let menu: MonitorMenu | null = null;
  if (view !== null) menu = monitorMenu({ ...view, kind }, inFlight, setupReason);
  else if (region.status === "failed")
    menu = readFailedMenu(kind, monitoring.read.reading, monitoring.readRefused);

  // Only a first read still on its way leaves nothing to open.
  const waiting = menu === null;

  // What the reader's own last gesture did.
  const notice = controlNotice({
    failed: monitoring.actionFailed,
    refusal: monitoring.actionRefusal,
    monitoredScope: monitoring.monitoredScope,
    run: monitoring.run,
    about: { kind, source: view?.source ?? null },
  });
  const outcome = notice === null || notice.sentence === dismissedSentence ? null : notice;

  // One representation of "the menu is on screen", so the notice's two homes cannot both render.
  const openMenu = open ? menu : null;
  const standaloneNotice = openMenu === null ? outcome : null;
  const standaloneSentence = standaloneNotice?.sentence ?? null;
  const placement = useAnchoredTo(triggerRef, noticeRef, standaloneSentence);

  // Inside the panel, above the rows it reports on. The view's own refusal and the setup reason are
  // stated here only, where the rows they concern are on screen, rather than beside the control on
  // every entity page.
  let menuNotice: Notice | null = outcome;
  if (menuNotice === null && monitoring.acting) {
    menuNotice = { kind: "muted", sentence: WAITING_FOR_WHISPARR };
  }
  const standingReason = openMenu?.reason ?? setupReason;
  if (menuNotice === null && standingReason !== null) {
    menuNotice = { kind: "warning", sentence: standingReason };
  }

  const act = (route: MonitorActionRoute, item: MonitorMenuItem) => {
    setDismissedSentence(null);
    monitoring.act(route, bodyFor(item));
  };

  // In the capture phase, which the press or key that closed the menu has already passed, so the
  // notice that gesture moves beneath the control stays until the next one.
  useEffect(() => {
    if (standaloneSentence === null) return;
    const onPointerDown = (event: PointerEvent) => {
      const target = event.target as Node;
      if (noticeRef.current?.contains(target) || triggerRef.current?.contains(target)) return;
      setDismissedSentence(standaloneSentence);
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") setDismissedSentence(standaloneSentence);
    };
    document.addEventListener("pointerdown", onPointerDown, true);
    document.addEventListener("keydown", onKeyDown, true);
    return () => {
      document.removeEventListener("pointerdown", onPointerDown, true);
      document.removeEventListener("keydown", onKeyDown, true);
    };
  }, [standaloneSentence]);

  const label = waiting ? nameWithReason(name, WAITING_FOR_WHISPARR) : name;

  return (
    <div>
      <button
        ref={triggerRef}
        type="button"
        className={[
          "relative",
          HERO_ACTION_BUTTON_CLASS,
          monitored ? "border-accent" : "border-border",
          waiting ? "opacity-60" : HERO_ACTION_ENABLED_CLASS,
        ].join(" ")}
        style={waiting ? CURSOR_FOR_A_DEAD_CONTROL : undefined}
        aria-disabled={waiting ? "true" : undefined}
        aria-haspopup="menu"
        aria-expanded={open}
        // With no visible label the accessible name is the only name the control has. The hover
        // text is that same string.
        aria-label={label}
        title={label}
        onClick={() => {
          if (!waiting) setOpen(!open);
        }}
      >
        {showsMonitored ? <span className="absolute inset-0 rounded-lg bg-accent/10" /> : null}
        {waiting ? (
          <Spinner className="relative h-4 w-4" />
        ) : (
          <span aria-hidden="true" className="relative flex">
            <WhisparrLogo className="h-4 w-4" />
          </span>
        )}
        {showsMonitored ? (
          <svg
            viewBox="0 0 24 24"
            className="absolute bottom-0 right-0 h-3 w-3 rounded-full bg-card text-accent"
            aria-hidden="true"
            focusable="false"
            role="presentation"
            fill="none"
            stroke="currentColor"
            strokeWidth="3"
            strokeLinecap="round"
            strokeLinejoin="round"
          >
            <path d="M20 6 9 17l-5-5" />
          </svg>
        ) : null}
      </button>

      {openMenu === null ? null : (
        <ChoiceOverlay<MenuChoice>
          name={name}
          rows={[
            ...openMenu.items.map(choiceOf),
            ...(openMenu.readAgain === null ? [] : [readAgainChoice(openMenu.readAgain)]),
          ]}
          links={
            whisparrUrl === null
              ? []
              : [{ key: "whisparr", label: OPEN_IN_WHISPARR, href: whisparrUrl }]
          }
          notice={menuNotice}
          coveLinks={coveLinks}
          closeLabel={BULK_CLOSE}
          anchor={triggerRef}
          // The menu stays open while the action runs and every item disables until the state has
          // been read back, so what the reader sees next is what the instance answered. A link
          // answers null, which closes the menu.
          onChoose={(choice) => {
            if (choice === null) {
              setOpen(false);
              return;
            }
            const { item } = choice;
            if (item === "readAgain") {
              monitoring.readAgain();
              return;
            }
            // All scenes is sent again: it monitors the listed scenes that an earlier job left out.
            if (item.item === "scope" && item.selected && item.scope !== "allScenes") return;
            const route = routeFor(item, monitored);
            const message = monitorConfirmation(item, 1, kind);
            // The menu closes first: it draws above the dialog's backdrop. A confirmed action then
            // reports beneath the control.
            if (message !== null) {
              setOpen(false);
              setConfirming({ item, route, message });
              return;
            }
            act(route, item);
          }}
        />
      )}

      {confirming === null ? null : (
        <PortaledConfirm
          label={confirming.item.label}
          message={confirming.message}
          // Every confirmed row starts downloads or cannot be undone from Cove.
          destructive
          onConfirm={() => {
            act(confirming.route, confirming.item);
            setConfirming(null);
            triggerRef.current?.focus();
          }}
          onCancel={() => {
            setConfirming(null);
            triggerRef.current?.focus();
          }}
        />
      )}

      {/* Beneath the control rather than in place of it: the control reports what the entity is and
          this reports what the last gesture did. Portaled for the reason the menu is, since `z-50`
          does not escape the clipping hero. With the menu open the panel holds this instead. */}
      {createPortal(
        <div ref={noticeRef} style={placement.at} className="fixed z-50 w-72">
          <OutcomeLine
            kind={standaloneNotice?.kind ?? "muted"}
            sentence={standaloneSentence}
            coveLinks={coveLinks}
            className={standaloneNotice === null ? undefined : NOTICE_SURFACE_CLASS}
          />
        </div>,
        document.body,
      )}
    </div>
  );
}
