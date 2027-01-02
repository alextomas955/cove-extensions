/**
 * The Whisparr control in a detail page's action row, and the menu it opens.
 *
 * Cove spreads its slot context as top-level props.
 */
import { useRef, useState } from "react";
import type { Performer, Studio } from "@cove/host/api/types";

import { pausedIn, sourceIn } from "../common/lib/setupState";
import { useAccess } from "../common/lib/useAccess";
import { useQualityProfiles } from "../common/lib/useQualityProfiles";
import { useSetup } from "../common/lib/useSetup";
import { AllScenesConfirm } from "../common/ui/AllScenesConfirm";
import { deriveAsyncRegionState } from "../common/ui/asyncRead";
import { searchWhilePaused } from "../common/ui/copy";
import type { Outcome } from "../common/ui/OutcomeLine";
import { CoveLinksContext } from "../common/ui/PlaceSentence";
import { PortaledConfirm } from "../common/ui/PortaledConfirm";
import { QualityProfilePanel } from "../common/ui/QualityProfilePanel";
import type { WhisparrEntityKind } from "../wire";
import { MONITOR_ACTIONS, type MonitorActionId } from "./monitorActions";
import { ENTITY_PROFILE_EXPLANATION } from "./monitoringCopy";
import { monitorMenu, readFailedMenu, type MonitorMenu, type MonitorMenuItem } from "./monitorMenu";
import { MonitorMenuOverlay } from "./MonitorMenuOverlay";
import { MonitorNotice } from "./MonitorNotice";
import { controlNotice, isMade, type MonitorAsk } from "./monitorPress";
import { controlName, MonitorTrigger } from "./MonitorTrigger";
import { SearchNameDialog } from "./SearchNameDialog";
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
  const { state: setup, query: setupQuery } = useSetup();
  const { canChange, canOpenSettings, canResume } = useAccess();
  const [open, setOpen] = useState<"menu" | "profiles" | "searchName" | null>(null);
  const [confirming, setConfirming] = useState<{
    id: MonitorActionId;
    ask: MonitorAsk;
    /** Null for all scenes, whose question counts them. */
    message: string | null;
  } | null>(null);
  /** Whether the last press was a search that a pause of the downloads held back. */
  const [searchHeldBack, setSearchHeldBack] = useState(false);
  // The notice the user dismissed. What the work then ends with shows again.
  const [dismissed, setDismissed] = useState<Outcome | null>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);

  const view = monitoring.view;
  const monitored = view?.monitored === true;
  const readFailed = deriveAsyncRegionState(monitoring.read).status === "failed";
  const name = controlName(view, readFailed);

  // The action or the read that follows it, so no second gesture starts before the first settles.
  const inFlight = monitoring.changing || (monitoring.read.reading && view !== null);
  // A failed read still opens, because a hover title does not reach a touch user.
  let menu: MonitorMenu | null = null;
  if (view !== null) menu = monitorMenu(view, inFlight, setup, canChange);
  else if (readFailed) menu = readFailedMenu(kind, monitoring.readRefused);

  const said = controlNotice(monitoring.press, {
    kind,
    view,
    menuReason: menu?.reason ?? null,
    run: monitoring.run,
    canResume,
  });
  // The sentence of work that goes on changes with its count.
  const isDismissed =
    said?.sentence === dismissed?.sentence || (said?.mark === "busy" && dismissed?.mark === "busy");
  let outcome: Outcome | null = isDismissed ? null : said;
  // Over what the press before it came to, which shows again once this is dismissed.
  if (searchHeldBack) outcome = { mark: "problem", sentence: searchWhilePaused(canResume) };

  const openMenu = open === "menu" ? menu : null;

  const profileId = view?.qualityProfileId ?? null;
  const { offered } = useQualityProfiles(
    profileId !== null &&
      openMenu?.items.some(({ id, reason }) => id === "qualityProfile" && reason === null) === true,
  );
  const profileName = offered?.find(({ id }) => id === profileId)?.name ?? null;

  const act = (ask: MonitorAsk) => {
    setDismissed(null);
    setSearchHeldBack(false);
    monitoring.act(ask);
  };

  const answerQuestion = (ask: MonitorAsk | null) => {
    if (ask !== null) act(ask);
    setConfirming(null);
    triggerRef.current?.focus();
  };

  const choose = (item: MonitorMenuItem | null) => {
    if (item === null) {
      setOpen(null);
      return;
    }
    const { id, selected } = item;
    const { route: verb, scope, confirmation } = MONITOR_ACTIONS[id];
    if (verb === "quality-profile") {
      setOpen("profiles");
      return;
    }
    if (verb === "search-name") {
      setOpen("searchName");
      return;
    }
    // All scenes is sent again: it monitors the listed scenes that an earlier job left out.
    if (id === "monitorNewReleases" && selected) return;
    const ask = { verb, scope };
    const message = confirmation?.(1, kind) ?? null;
    // The menu closes first: it draws above the dialog's backdrop. A confirmed action then reports
    // beneath the control.
    if (id === "monitorAllScenes" || message !== null) {
      setOpen(null);
      const heldBack = id === "searchAllMonitored" && pausedIn(setup);
      setSearchHeldBack(heldBack);
      // The pause can be over since this page read it. The next press then asks.
      if (heldBack) void setupQuery.refetch();
      else setConfirming({ id, ask, message });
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
          inWhisparr={view?.present === true}
          monitored={monitored}
          waiting={menu === null}
          changing={monitoring.changing}
          open={open !== null}
          onPress={() => setOpen(open === null ? "menu" : null)}
        />

        {openMenu !== null && (
          <MonitorMenuOverlay
            name={name}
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

        {open === "searchName" && (
          <SearchNameDialog
            monitoring={monitoring}
            onSend={(changed) => act({ verb: "search-name", scope: null, name: changed })}
            onMade={() => setOpen(null)}
            onLeave={() => {
              setOpen(null);
              // The dialog stated why a name was not changed. It states no other result.
              const { press, changing } = monitoring;
              const isSearchName = press.kind !== "atRest" && press.sent.verb === "search-name";
              if (isSearchName && !changing && !isMade(press, view)) {
                setDismissed(said);
              }
            }}
          />
        )}

        {confirming?.id === "monitorAllScenes" && (
          <AllScenesConfirm
            kind={kind}
            entityIds={[coveId]}
            source={sourceIn(setup)}
            downloadsPaused={pausedIn(setup)}
            onConfirm={() => answerQuestion(confirming.ask)}
            onCancel={() => answerQuestion(null)}
          />
        )}

        {confirming?.message != null && (
          <PortaledConfirm
            label={MONITOR_ACTIONS[confirming.id].label}
            message={confirming.message}
            destructive={false}
            onConfirm={() => answerQuestion(confirming.ask)}
            onCancel={() => answerQuestion(null)}
          />
        )}

        <MonitorNotice
          outcome={open === null ? outcome : null}
          trigger={triggerRef}
          onDismiss={() => {
            if (searchHeldBack) setSearchHeldBack(false);
            else setDismissed(said);
          }}
        />
      </div>
    </CoveLinksContext>
  );
}
