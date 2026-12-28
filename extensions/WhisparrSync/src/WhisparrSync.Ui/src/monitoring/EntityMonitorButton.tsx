/**
 * The Whisparr control in a detail page's action row, and the menu it opens.
 *
 * Cove spreads its slot context as top-level props.
 */
import { useRef, useState } from "react";
import type { Performer, Studio } from "@cove/host/api/types";

import { useAccess } from "../common/lib/useAccess";
import { useQualityProfiles } from "../common/lib/useQualityProfiles";
import { useSetup } from "../common/lib/useSetup";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { sourceName } from "../common/ui/copy";
import { CoveLinksContext } from "../common/ui/PlaceSentence";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { QualityProfilePanel } from "../common/ui/QualityProfilePanel";
import type { WhisparrEntityKind } from "../wire";
import { MONITOR_ACTIONS, routeFor, type MonitorActionId } from "./monitorActionsLogic";
import { ENTITY_PROFILE_EXPLANATION } from "./monitoringCopy";
import {
  monitorMenu,
  readFailedMenu,
  type MonitorMenu,
  type MonitorMenuItem,
} from "./monitorMenuLogic";
import { MonitorMenuOverlay } from "./MonitorMenuOverlay";
import { MonitorNotice } from "./MonitorNotice";
import { controlNotice, type MonitorAsk } from "./monitorPressLogic";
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
  const [open, setOpen] = useState<"menu" | "profiles" | null>(null);
  const [confirming, setConfirming] = useState<{
    id: MonitorActionId;
    ask: MonitorAsk;
    message: string;
  } | null>(null);
  // The notice the user dismissed. A later sentence, such as the end of the job, shows again.
  const [dismissedSentence, setDismissedSentence] = useState<string | null>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);

  const view = monitoring.view;
  const monitored = view?.monitored === true;
  const readFailed = deriveAsyncRegionState(monitoring.read).status === "failed";
  const name = controlName(view, readFailed);

  // The action or the read that follows it, so no second gesture starts before the first settles.
  const inFlight =
    monitoring.press.kind === "inFlight" || (monitoring.read.reading && view !== null);
  // A failed read still opens, because a hover title does not reach a touch user.
  let menu: MonitorMenu | null = null;
  if (view !== null)
    menu = monitorMenu(view, inFlight, setup, canChange, monitoring.newReleasesUnderWay);
  else if (readFailed) menu = readFailedMenu(kind, monitoring.readRefused);

  const latest = controlNotice(monitoring.press, {
    kind,
    view,
    menuReason: menu?.reason ?? null,
    run: monitoring.run,
  });
  const outcome = latest === null || latest.sentence === dismissedSentence ? null : latest;

  const openMenu = open === "menu" ? menu : null;

  const profileId = view?.qualityProfileId ?? null;
  const { offered } = useQualityProfiles(
    profileId !== null &&
      openMenu?.items.some(({ id, reason }) => id === "qualityProfile" && reason === null) === true,
  );
  const profileName = offered?.find(({ id }) => id === profileId)?.name ?? null;

  const act = (ask: MonitorAsk) => {
    setDismissedSentence(null);
    monitoring.act(ask);
  };

  const choose = (item: MonitorMenuItem | null) => {
    if (item === null) {
      setOpen(null);
      return;
    }
    const { id, selected } = item;
    const verb = routeFor(id, kind, monitored);
    if (verb === "quality-profile") {
      setOpen("profiles");
      return;
    }
    // All scenes is sent again: it monitors the listed scenes that an earlier job left out. So is
    // new releases of a performer: the page can be older than a change made in Whisparr.
    if (id === "monitorNewReleases" && selected && kind === "studio") return;
    const { scope, confirmation } = MONITOR_ACTIONS[id];
    const ask = { verb, scope };
    const source = sourceName(setup.kind === "ready" ? setup.source : null);
    const message = confirmation?.(1, kind, source) ?? null;
    // The menu closes first: it draws above the dialog's backdrop. A confirmed action then reports
    // beneath the control.
    if (message !== null) {
      setOpen(null);
      setConfirming({ id, ask, message });
      return;
    }
    // A job's result comes later, so it is stated under the control. Unmonitor leaves the menu open
    // with the rows for its new state.
    if (id !== "unmonitor") setOpen(null);
    act(ask);
  };

  return (
    <CoveLinksContext value={canOpenSettings}>
      <div>
        <MonitorTrigger
          ref={triggerRef}
          name={name}
          monitored={monitored}
          waiting={menu === null}
          open={open !== null}
          onPress={() => setOpen(open === null ? "menu" : null)}
        />

        {openMenu !== null && (
          <MonitorMenuOverlay
            name={name}
            kind={kind}
            menu={openMenu}
            profileName={profileName}
            monitoring={monitoring}
            readFailed={readFailed}
            outcome={outcome}
            canChange={canChange}
            anchor={triggerRef}
            onChoose={choose}
          />
        )}

        {open === "profiles" && (
          <QualityProfilePanel
            explanation={ENTITY_PROFILE_EXPLANATION}
            chosenId={profileId}
            anchor={triggerRef}
            onChoose={(profile) => {
              setOpen(null);
              if (profile !== null) act({ verb: "quality-profile", scope: null, profile });
            }}
          />
        )}

        {confirming !== null && (
          <PortaledConfirm
            label={MONITOR_ACTIONS[confirming.id].label}
            message={confirming.message}
            destructive={MONITOR_ACTIONS[confirming.id].cannotBeUndoneFor === kind}
            onConfirm={() => {
              act(confirming.ask);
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
          outcome={open === null ? outcome : null}
          trigger={triggerRef}
          onDismiss={setDismissedSentence}
        />
      </div>
    </CoveLinksContext>
  );
}
