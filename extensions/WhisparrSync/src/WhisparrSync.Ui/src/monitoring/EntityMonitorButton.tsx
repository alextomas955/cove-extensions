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

import { useSetupReadiness } from "../common/lib/useSetupReadiness";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import {
  allScenesConfirmation,
  WAITING_FOR_WHISPARR,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
  WHISPARR_NOT_CONNECTED,
  WHISPARR_NOT_MONITORED,
  WHISPARR_STATUS_UNKNOWN,
  WHISPARR_UNREAD,
} from "../common/ui/copy";
import type { EntityMonitoringView, MonitorEntityRequest } from "../wire";
import { SettingsPathSentence } from "../common/ui/SettingsPathSentence";
import { EntityMonitorMenu, NOTICE_SURFACE_CLASS } from "./EntityMonitorMenu";
import { ConfirmDialog } from "@cove/runtime/components";
import {
  controlNotice,
  addsTheBackCatalogue,
  monitorMenu,
  READ_FAILED_MENU,
  routeFor,
  type MonitorActionRoute,
  type MonitorMenu,
  type MonitorMenuItem,
  type SelectableKind,
} from "./monitorMenuLogic";
import { useAnchoredTo } from "./useAnchoredTo";
import { WhisparrMark } from "./WhisparrMark";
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
  "inline-flex h-10 w-10 items-center justify-center rounded-lg border bg-card transition-colors";

// What the control looks like while its first read is on its way: dimmed, with its hover response
// held back, so it does not read as pressable.
const HERO_ACTION_ENABLED_CLASS = "hover:border-accent hover:text-foreground";
const HERO_ACTION_DISABLED_CLASS = "opacity-50";

// The cursor cannot come from a class. The host declares `cursor: pointer` on every button outside
// any layer, and an unlayered declaration beats every layered utility whatever its specificity.
const CURSOR_FOR_A_DEAD_CONTROL = { cursor: "not-allowed" } as const;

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
  if (view.refusal === "notConfigured") return WHISPARR_NOT_CONNECTED;
  if (view.refusal !== "none") return WHISPARR_STATUS_UNKNOWN;
  if (view.monitored) return WHISPARR_MONITORED;
  return view.present === true ? WHISPARR_IN_WHISPARR_NOT_MONITORED : WHISPARR_NOT_MONITORED;
}

function EntityMonitorControl({
  kind,
  coveId,
}: Readonly<{ kind: SelectableKind; coveId: number }>) {
  const monitoring = useMonitoring(kind, coveId);
  const setupReason = useSetupReadiness();
  const [open, setOpen] = useState(false);
  const [confirming, setConfirming] = useState<{
    item: MonitorMenuItem;
    route: MonitorActionRoute;
  } | null>(null);
  // The notice a press or an Escape away from it took off the screen. A later sentence, such as the
  // end of the job behind it, shows again. The job is still followed, so the entity is read again
  // when it ends.
  const [dismissedSentence, setDismissedSentence] = useState<string | null>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const noticeRef = useRef<HTMLParagraphElement>(null);
  const placement = useAnchoredTo(triggerRef);

  const view = monitoring.view;
  const monitored = view?.monitored === true;
  const region = deriveAsyncRegionState(monitoring.read);
  const name = controlName(view, region.status === "failed");
  // The tint and the tick wait for an answer. The mark is drawn whatever the read answers.
  const showsMonitored = region.status === "content" && monitored;

  // The action or the read that follows it, so no second gesture starts before the first settles.
  const inFlight = monitoring.acting || (monitoring.read.reading && view !== null);
  // A failed read still opens, so the reason is stated on screen rather than only in a hover title
  // that a touch reader never sees and a disabled button keeps out of the tab order.
  let menu: MonitorMenu | null = null;
  if (view !== null) menu = monitorMenu({ ...view, kind }, inFlight, setupReason);
  else if (region.status === "failed") menu = READ_FAILED_MENU;

  // Only a first read still on its way leaves nothing to open.
  const cannotBePressed = menu === null;

  // What the reader's own last gesture did.
  const notice = controlNotice({
    failed: monitoring.actionFailed,
    refusal: monitoring.actionRefusal,
    run: monitoring.run,
    about: { kind, source: view?.source ?? null },
  });
  const outcome = notice === dismissedSentence ? null : notice;

  // One representation of "the menu is on screen", so the notice's two homes cannot both render.
  const openMenu = open ? menu : null;
  const standaloneNotice = openMenu === null ? outcome : null;

  const act = (route: MonitorActionRoute, item: MonitorMenuItem) => {
    setDismissedSentence(null);
    monitoring.act(route, bodyFor(item));
  };

  // In the capture phase, which the press or key that closed the menu has already passed, so the
  // notice that gesture moves beneath the control stays until the next one.
  useEffect(() => {
    if (standaloneNotice === null) return;
    const onPointerDown = (event: PointerEvent) => {
      const target = event.target as Node;
      if (noticeRef.current?.contains(target) || triggerRef.current?.contains(target)) return;
      setDismissedSentence(standaloneNotice);
    };
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") setDismissedSentence(standaloneNotice);
    };
    document.addEventListener("pointerdown", onPointerDown, true);
    document.addEventListener("keydown", onKeyDown, true);
    return () => {
      document.removeEventListener("pointerdown", onPointerDown, true);
      document.removeEventListener("keydown", onKeyDown, true);
    };
  }, [standaloneNotice]);

  return (
    <div>
      <button
        ref={triggerRef}
        type="button"
        className={[
          "relative",
          HERO_ACTION_BUTTON_CLASS,
          monitored ? "border-accent" : "border-border",
          cannotBePressed ? HERO_ACTION_DISABLED_CLASS : HERO_ACTION_ENABLED_CLASS,
        ].join(" ")}
        style={cannotBePressed ? CURSOR_FOR_A_DEAD_CONTROL : undefined}
        disabled={cannotBePressed}
        aria-haspopup="menu"
        aria-expanded={open}
        // With no visible label the accessible name is the only name the control has. The hover
        // text is that same string.
        aria-label={name}
        title={name}
        onClick={() => {
          setOpen(!open);
        }}
      >
        {showsMonitored ? (
          // The mark is a filled two-tone disc, so it can neither invert on a fill nor dim. A tint
          // behind it lifts the border without competing with the mark's own colour.
          <span className="absolute inset-0 rounded-lg bg-accent/10" />
        ) : null}
        <WhisparrMark className="relative h-5 w-5" />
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
        <EntityMonitorMenu
          menu={openMenu}
          label={name}
          triggerRef={triggerRef}
          // Inside the menu's own container, so it sits below the rows it reports on rather than
          // over them. The view's own refusal and the setup reason are stated here only, where the
          // rows they concern are on screen, rather than beside the control on every entity page.
          notice={
            outcome ??
            (monitoring.acting ? WAITING_FOR_WHISPARR : null) ??
            openMenu.reason ??
            setupReason
          }
          whisparrUrl={view?.whisparrUrl ?? null}
          // Open under the confirmation, so a confirmed action reports where every other one does.
          suspended={confirming !== null}
          // The menu stays open while the action runs and every item disables until the state has
          // been read back, so what the reader sees next is what the instance answered.
          onSelect={(item) => {
            if (item.item === "scope" && item.selected) return;
            const route = routeFor(item, monitored);
            if (addsTheBackCatalogue(item)) {
              setConfirming({ item, route });
              return;
            }
            act(route, item);
          }}
          onClose={() => {
            setOpen(false);
          }}
        />
      )}

      {confirming === null
        ? null
        : // Portaled for the reason the menu is: the host's hero clips its children, and the
          // dialog's own `fixed inset-0` would be cut to that rectangle rather than cover the page.
          createPortal(
            <ConfirmDialog
              open
              // Red, because no later choice takes back the scenes it marks wanted.
              destructive
              title={confirming.item.label}
              confirmLabel={confirming.item.label}
              message={allScenesConfirmation(1, kind)}
              onConfirm={() => {
                act(confirming.route, confirming.item);
                setConfirming(null);
              }}
              onCancel={() => {
                setConfirming(null);
              }}
            />,
            document.body,
          )}

      {standaloneNotice === null
        ? null
        : // Beneath the control rather than in place of it: the control reports what the entity is
          // and this reports what the last gesture did. Portaled for the reason the menu is, since
          // `z-50` does not escape the clipping hero. With the menu open its container holds this
          // instead.
          createPortal(
            <p
              ref={noticeRef}
              role="status"
              style={placement.at}
              className={`fixed z-50 w-72 ${NOTICE_SURFACE_CLASS}`}
            >
              <SettingsPathSentence sentence={standaloneNotice} />
            </p>,
            document.body,
          )}
    </div>
  );
}
