/** The menu that the Whisparr button of a detail page opens. */
import type { ComponentProps } from "react";

import {
  ChoiceOverlay,
  type ChoiceNotice,
  type ChoiceRow,
  type RowIcon,
} from "../common/ui/ChoiceOverlay";
import { WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { noticeTextOf } from "../common/ui/Notice";
import type { Outcome } from "../common/ui/OutcomeLine";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import { MONITOR_ACTIONS, type MonitorActionId } from "./monitorActionsLogic";
import { MONITOR_SCOPE_FACT, MONITOR_SCOPE_VALUE } from "./monitoringCopy";
import {
  menuState,
  type MenuReason,
  type MonitorMenu,
  type MonitorMenuItem,
} from "./monitorMenuLogic";
import type { useMonitoring } from "./useMonitoring";

/**
 * The glyph each item draws, read from the shared verb it carries out, so one verb keeps one glyph
 * wherever it is offered. Total by type, so an item added later fails the build rather than drawing
 * no glyph.
 */
export const MONITOR_ITEM_ICON: Record<MonitorActionId, RowIcon> = {
  monitorNewReleases: VERB_GLYPH.monitorNewReleases,
  monitorAllScenes: VERB_GLYPH.monitorBackCatalogue,
  monitor: VERB_GLYPH.monitor,
  unmonitor: VERB_GLYPH.unmonitor,
  addMyScenes: VERB_GLYPH.add,
  linkFiles: VERB_GLYPH.linkFiles,
  searchAllMonitored: VERB_GLYPH.search,
};

/** One row of the menu, which carries its item out against the entity. */
type MenuChoice = ChoiceRow & { readonly item: MonitorMenuItem };

function choiceOf(item: MonitorMenuItem): MenuChoice {
  const { label, detail } = MONITOR_ACTIONS[item.id];
  return {
    key: item.id,
    label,
    icon: MONITOR_ITEM_ICON[item.id],
    detail,
    reason: item.reason,
    checked: item.selected,
    // The first of the actions on what the reader owns, below the ones that change monitoring.
    startsGroup: item.id === "addMyScenes",
    item,
  };
}

function noticeOf({ kind, sentence }: MenuReason): ChoiceNotice {
  return kind === "problem"
    ? { kind: "box", tone: "problem", text: noticeTextOf(sentence) }
    : { kind: "line", mark: kind === "busy" ? "busy" : null, sentence };
}

/**
 * What stands in the panel, above the rows it is about. A problem that takes the rows away outranks
 * the last gesture's answer, because its box holds the way out. The menu's own reason is stated here
 * only, rather than beside the control on every entity page.
 */
function menuNotice(reason: MenuReason | null, outcome: Outcome | null): ChoiceNotice | null {
  if (reason !== null && (reason.kind !== "busy" || outcome === null)) return noticeOf(reason);
  return outcome === null ? null : { kind: "line", ...outcome };
}

export function MonitorMenuOverlay({
  name,
  menu,
  monitoring: { view, read, readRefused, readAgain },
  readFailed,
  outcome,
  canChange,
  anchor,
  onChoose,
}: Readonly<{
  name: string;
  menu: MonitorMenu;
  monitoring: ReturnType<typeof useMonitoring>;
  /** The read failed with no answer before it. */
  readFailed: boolean;
  /** What the last press came to, or null when there is nothing to say. */
  outcome: Outcome | null;
  canChange: boolean;
  anchor: ComponentProps<typeof ChoiceOverlay>["anchor"];
  /** Null for a press on what is no row, which closes the menu. */
  onChoose: (item: MonitorMenuItem | null) => void;
}>) {
  // The rows show a studio's scope, and an account that cannot change Whisparr is offered none.
  const scopeOnly = !canChange && view?.monitored === true ? view.scope : null;

  return (
    <ChoiceOverlay<MenuChoice>
      name={name}
      state={readRefused ? null : menuState(view, readFailed)}
      rows={menu.items.map(choiceOf)}
      whisparrUrl={view?.whisparrUrl}
      notice={menuNotice(menu.reason, outcome)}
      tryAgain={
        menu.offersReadAgain
          ? { reason: read.reading ? WAITING_FOR_WHISPARR : null, onPress: readAgain }
          : null
      }
      anchor={anchor}
      onChoose={(choice) => {
        onChoose(choice?.item ?? null);
      }}
    >
      {scopeOnly === null ? null : (
        <dl className="flex items-center justify-between gap-3 text-sm">
          <dt className="text-secondary">{MONITOR_SCOPE_FACT}</dt>
          <dd className="text-foreground">{MONITOR_SCOPE_VALUE[scopeOnly]}</dd>
        </dl>
      )}
    </ChoiceOverlay>
  );
}
