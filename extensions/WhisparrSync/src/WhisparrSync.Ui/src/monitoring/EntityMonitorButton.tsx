/**
 * The Whisparr control in a detail page's own action row, and the menu it opens.
 *
 * The host spreads its slot context as top-level props. Only the Cove id is read; the identifier
 * Whisparr is given is re-resolved on the server.
 */
import { useRef, useState } from "react";
import type { Performer, Studio } from "@cove/host/api/types";

import { useAccess } from "../common/lib/useAccess";
import { useSetup } from "../common/lib/useSetup";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { CoveLinksContext } from "../common/ui/PlaceSentence";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import type { WhisparrEntityKind } from "../wire";
import {
  cannotBeUndone,
  monitorConfirmation,
  monitorMenu,
  readFailedMenu,
  routeFor,
  type MonitorActionRoute,
  type MonitorMenu,
  type MonitorMenuItem,
} from "./monitorMenuLogic";
import { MonitorMenuOverlay } from "./MonitorMenuOverlay";
import { MonitorNotice } from "./MonitorNotice";
import { controlNotice } from "./monitorPressLogic";
import { controlName, MonitorTrigger } from "./MonitorTrigger";
import { useMonitoring } from "./useMonitoring";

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
}: Readonly<{ kind: WhisparrEntityKind; coveId: number }>) {
  const monitoring = useMonitoring(kind, coveId);
  const setup = useSetup().state;
  const { canChange, canOpenSettings } = useAccess();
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

  const view = monitoring.view;
  const monitored = view?.monitored === true;
  const readFailed = deriveAsyncRegionState(monitoring.read).status === "failed";
  const name = controlName(view, readFailed);

  // The action or the read that follows it, so no second gesture starts before the first settles.
  const inFlight =
    monitoring.press.kind === "inFlight" || (monitoring.read.reading && view !== null);
  // A failed read still opens, so the reason is stated on screen rather than only in a hover title
  // that a touch reader never sees.
  let menu: MonitorMenu | null = null;
  if (view !== null) menu = monitorMenu(view, inFlight, setup, canChange);
  else if (readFailed) menu = readFailedMenu(kind, monitoring.readRefused);

  const latest = controlNotice(monitoring.press, {
    kind,
    view,
    menuReason: menu?.reason ?? null,
    run: monitoring.run,
  });
  const outcome = latest === null || latest.sentence === dismissedSentence ? null : latest;

  // One representation of "the menu is on screen", so the outcome's two homes cannot both render.
  const openMenu = open ? menu : null;

  const act = (route: MonitorActionRoute, item: MonitorMenuItem) => {
    setDismissedSentence(null);
    // An item expressing no scope sends none rather than a default.
    monitoring.act(route, item.item === "scope" ? item.scope : null);
  };

  const choose = (item: MonitorMenuItem | null) => {
    if (item === null) {
      setOpen(false);
      return;
    }
    // All scenes is sent again: it monitors the listed scenes that an earlier job left out.
    if (item.item === "scope" && item.selected && item.scope !== "allScenes") return;
    const route = routeFor(item, monitored);
    const message = monitorConfirmation(item, 1, kind);
    // The menu closes first: it draws above the dialog's backdrop. A confirmed action then reports
    // beneath the control.
    if (message !== null) {
      setOpen(false);
      setConfirming({ item, route, message });
      return;
    }
    // A job's result comes later, so it is stated under the control. Unmonitor leaves the menu open
    // with the rows for its new state.
    if (item.item === "secondary") setOpen(false);
    act(route, item);
  };

  return (
    <CoveLinksContext value={canOpenSettings}>
      <div>
        <MonitorTrigger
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
          <MonitorMenuOverlay
            name={name}
            menu={openMenu}
            monitoring={monitoring}
            readFailed={readFailed}
            outcome={outcome}
            canChange={canChange}
            anchor={triggerRef}
            onChoose={choose}
          />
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

        <MonitorNotice
          outcome={openMenu === null ? outcome : null}
          trigger={triggerRef}
          onDismiss={setDismissedSentence}
        />
      </div>
    </CoveLinksContext>
  );
}
