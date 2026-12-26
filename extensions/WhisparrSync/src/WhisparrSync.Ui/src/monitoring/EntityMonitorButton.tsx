/**
 * The Whisparr control in a detail page's own action row, and the menu it opens.
 *
 * The host spreads its slot context as top-level props. Only the Cove id is read; the identifier
 * Whisparr is given is re-resolved on the server.
 */
import { useRef, useState } from "react";
import { createPortal } from "react-dom";
import type { Performer, Studio } from "@cove/host/api/types";

import { useAccess } from "../common/lib/useAccess";
import { useSetup } from "../common/lib/useSetup";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { ChoiceOverlay } from "../common/ui/ChoiceOverlay";
import { WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { MONITOR_SCOPE_FACT, MONITOR_SCOPE_VALUE } from "./monitoringCopy";
import { MarkedLine } from "../common/ui/MarkedLine";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { useAnchoredTo } from "../common/ui/useAnchoredTo";
import {
  cannotBeUndone,
  menuState,
  monitorConfirmation,
  monitorMenu,
  readFailedMenu,
  routeFor,
  type MonitorActionRoute,
  type MonitorMenu,
  type MonitorMenuItem,
  type SelectableKind,
} from "./monitorMenuLogic";
import { useMonitoring } from "./useMonitoring";
import { controlNotice } from "./monitorPressLogic";
import { controlName, Trigger } from "./MonitorTrigger";
import { useDismissal, NOTICE_SURFACE_CLASS } from "./MonitorNotice";
import { type MenuChoice, choiceOf, menuNotice } from "./MonitorMenuOverlay";

export function WhisparrStudioActions({ studio }: Readonly<{ studio: Pick<Studio, "id"> }>) {
  return <EntityMonitorControl kind="studio" coveId={studio.id} />;
}

export function WhisparrPerformerActions({
  performer,
}: Readonly<{ performer: Pick<Performer, "id"> }>) {
  return <EntityMonitorControl kind="performer" coveId={performer.id} />;
}

function EntityMonitorControl({
  kind,
  coveId,
}: Readonly<{ kind: SelectableKind; coveId: number }>) {
  const monitoring = useMonitoring(kind, coveId);
  const setup = useSetup().state;
  const { canChange, canOpenSettings: coveLinks } = useAccess();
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
  const monitored = view?.monitored === true;
  const region = deriveAsyncRegionState(monitoring.read);
  const name = controlName(view, region.status === "failed");

  // The action or the read that follows it, so no second gesture starts before the first settles.
  const inFlight =
    monitoring.press.kind === "inFlight" || (monitoring.read.reading && view !== null);
  // A failed read still opens, so the reason is stated on screen rather than only in a hover title
  // that a touch reader never sees.
  let menu: MonitorMenu | null = null;
  if (view !== null) menu = monitorMenu({ ...view, kind }, inFlight, setup, canChange);
  else if (region.status === "failed") menu = readFailedMenu(kind, monitoring.readRefused);

  const latest = controlNotice(monitoring.press, {
    kind,
    view,
    menuReason: menu?.reason ?? null,
    run: monitoring.run,
  });
  const outcome = latest === null || latest.sentence === dismissedSentence ? null : latest;

  // One representation of "the menu is on screen", so the outcome's two homes cannot both render.
  const openMenu = open ? menu : null;
  const standalone = openMenu === null ? outcome : null;
  const standaloneSentence = standalone?.sentence ?? null;
  const placement = useAnchoredTo(triggerRef, noticeRef, standaloneSentence);

  const act = (route: MonitorActionRoute, item: MonitorMenuItem) => {
    setDismissedSentence(null);
    // An item expressing no scope sends none rather than a default.
    monitoring.act(route, item.item === "scope" ? item.scope : null);
  };

  useDismissal(standaloneSentence, noticeRef, triggerRef, setDismissedSentence);

  // The rows show a studio's scope, and an account that cannot change Whisparr is offered none.
  const scopeOnly = !canChange && view?.monitored === true ? view.scope : null;

  return (
    <div>
      <Trigger
        ref={triggerRef}
        name={name}
        monitored={monitored}
        waiting={menu === null}
        open={open}
        onPress={() => {
          setOpen(!open);
        }}
      />

      {openMenu !== null && (
        <ChoiceOverlay<MenuChoice>
          name={name}
          state={monitoring.readRefused ? null : menuState(view, region.status === "failed")}
          rows={openMenu.items.map((item, index, items) => choiceOf(item, index, items))}
          whisparrUrl={view?.whisparrUrl}
          notice={menuNotice(openMenu.reason, outcome)}
          tryAgain={
            openMenu.offersReadAgain
              ? {
                  reason: monitoring.read.reading ? WAITING_FOR_WHISPARR : null,
                  onPress: monitoring.readAgain,
                }
              : null
          }
          coveLinks={coveLinks}
          anchor={triggerRef}
          // A link answers null, which closes the menu.
          onChoose={(choice) => {
            if (choice === null) {
              setOpen(false);
              return;
            }
            const { item } = choice;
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
            // A job's result comes later, so it is stated under the control. Unmonitor leaves the
            // menu open with the rows for its new state.
            if (item.item === "secondary") setOpen(false);
            act(route, item);
          }}
        >
          {scopeOnly === null ? null : (
            <dl className="flex items-center justify-between gap-3 text-sm">
              <dt className="text-secondary">{MONITOR_SCOPE_FACT}</dt>
              <dd className="text-foreground">{MONITOR_SCOPE_VALUE[scopeOnly]}</dd>
            </dl>
          )}
        </ChoiceOverlay>
      )}

      {confirming !== null && (
        <PortaledConfirm
          label={confirming.item.label}
          message={confirming.message}
          destructive={cannotBeUndone(confirming.item)}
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
          <p
            role="status"
            aria-live="polite"
            className={standalone === null ? undefined : NOTICE_SURFACE_CLASS}
          >
            {standalone !== null && <MarkedLine {...standalone} coveLinks={coveLinks} />}
          </p>
        </div>,
        document.body,
      )}
    </div>
  );
}
