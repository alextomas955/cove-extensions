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
import { MONITOR_SCOPE_FACT, MONITOR_SCOPE_VALUE } from "./monitoringCopy";
import {
  menuState,
  monitorMenuItemKey,
  type MenuReason,
  type MonitorMenu,
  type MonitorMenuItem,
  type MonitorMenuItemKey,
} from "./monitorMenuLogic";
import type { useMonitoring } from "./useMonitoring";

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

/** One row of the menu, which carries its item out against the entity. */
type MenuChoice = ChoiceRow & { readonly item: MonitorMenuItem };

function choiceOf(
  item: MonitorMenuItem,
  index: number,
  items: readonly MonitorMenuItem[],
): MenuChoice {
  const key = monitorMenuItemKey(item);
  return {
    key,
    label: item.label,
    icon: MONITOR_ITEM_ICON[key],
    detail: item.detail,
    reason: item.reason,
    checked: item.item === "scope" ? (item.selected ?? undefined) : undefined,
    startsGroup: item.item === "secondary" && items[index - 1]?.item !== "secondary",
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
  coveLinks,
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
  coveLinks: boolean;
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
      rows={menu.items.map((item, index, items) => choiceOf(item, index, items))}
      whisparrUrl={view?.whisparrUrl}
      notice={menuNotice(menu.reason, outcome)}
      tryAgain={
        menu.offersReadAgain
          ? { reason: read.reading ? WAITING_FOR_WHISPARR : null, onPress: readAgain }
          : null
      }
      coveLinks={coveLinks}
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
