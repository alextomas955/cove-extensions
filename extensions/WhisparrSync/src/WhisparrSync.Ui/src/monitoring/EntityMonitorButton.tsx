/**
 * The Whisparr control in a detail page's own action row, and the menu it opens.
 *
 * The host spreads its slot context as top-level props. Only the Cove id is read; the identifier
 * Whisparr is given is re-resolved on the server.
 *
 * The host's `Studio` and `Performer` types cannot be generated into this bundle's wire types, so
 * these two prop shapes are hand-declared and pinned in a test against the host source.
 */
import { useRef, useState } from "react";
import { createPortal } from "react-dom";

import { useSetupReadiness } from "../common/lib/useSetupReadiness";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import {
  allScenesConfirmation,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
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
  controlUnavailability,
  addsTheBackCatalogue,
  monitorMenu,
  routeFor,
  type MonitorActionRoute,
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

// What the control looks like when there is nothing it can do: dimmed, with its hover response
// held back, so it does not read as pressable. The reason is the hover text, which Chrome shows on
// a disabled button.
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
function controlName(view: EntityMonitoringView | null): string {
  if (view === null) return WHISPARR_UNREAD;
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
  const triggerRef = useRef<HTMLButtonElement>(null);
  const placement = useAnchoredTo(triggerRef);

  const view = monitoring.view;
  const monitored = view?.monitored === true;
  const name = controlName(view);
  const region = deriveAsyncRegionState(monitoring.read);
  // The tint and the tick wait for an answer. The mark is drawn whatever the read answers.
  const showsMonitored = region.status === "content" && monitored;

  // The action or the read that follows it, so no second gesture starts before the first settles.
  const inFlight = monitoring.acting || (monitoring.read.reading && view !== null);
  const menu = view === null ? null : monitorMenu({ ...view, kind }, inFlight, setupReason);

  // A reason disables and an absent reason enables, so the control cannot be dimmed with nothing
  // to hear.
  const unavailable = controlUnavailability(region, menu);

  // With no visible label the accessible name is the only name the control has, so it leads and
  // the reason follows it. The hover text is that same string.
  const spoken = unavailable === null ? name : `${name}, ${unavailable}`;

  const cannotBePressed = unavailable !== null || region.status === "reading";

  // What the reader's own last gesture did. Which refusal speaks where is decided in
  // `controlNotice` alone.
  const outcome = controlNotice({
    failed: monitoring.actionFailed,
    refusal: monitoring.actionRefusal,
    run: monitoring.run,
  });
  // The view's own refusal is stated in the menu only. Beneath the control it would stand on the
  // page with no gesture behind it.
  const readNotice = controlNotice({ failed: false, refusal: view?.refusal ?? null, run: null });

  // One representation of "the menu is on screen", so the notice's two homes cannot both render.
  const openMenu = open ? menu : null;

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
        aria-label={spoken}
        title={spoken}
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
          // over them. The setup reason is stated here only, where the rows it disables are on
          // screen, rather than beside the control on every entity page.
          notice={outcome ?? readNotice ?? setupReason}
          whisparrUrl={view?.whisparrUrl ?? null}
          // The menu stays open while the action runs and every item disables until the state has
          // been read back, so what the reader sees next is what the instance answered.
          onSelect={(item) => {
            const route = routeFor(item, monitored);
            if (addsTheBackCatalogue(item)) {
              setConfirming({ item, route });
              return;
            }
            monitoring.act(route, bodyFor(item));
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
                monitoring.act(confirming.route, bodyFor(confirming.item));
                setConfirming(null);
              }}
              onCancel={() => {
                setConfirming(null);
              }}
            />,
            document.body,
          )}

      {outcome === null || openMenu !== null
        ? null
        : // Beneath the control rather than in place of it: the control reports what the entity is
          // and this reports what the last gesture did. Portaled for the reason the menu is, since
          // `z-50` does not escape the clipping hero. With the menu open its container holds this
          // instead.
          createPortal(
            <p
              role="status"
              style={placement.at}
              className={`fixed z-50 w-72 ${NOTICE_SURFACE_CLASS}`}
            >
              <SettingsPathSentence sentence={outcome} />
            </p>,
            document.body,
          )}
    </div>
  );
}
