/** The menu that the Whisparr button of a detail page opens. */
import type { ChoiceNotice, ChoiceRow, RowIcon } from "../common/ui/ChoiceOverlay";
import { noticeTextOf } from "../common/ui/Notice";
import type { Outcome } from "../common/ui/OutcomeLine";
import { VERB_GLYPH } from "../common/ui/verbGlyphs";
import {
  monitorMenuItemKey,
  type MenuReason,
  type MonitorMenuItem,
  type MonitorMenuItemKey,
} from "./monitorMenuLogic";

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
export type MenuChoice = ChoiceRow & { readonly item: MonitorMenuItem };

export function choiceOf(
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
export function menuNotice(
  reason: MenuReason | null,
  outcome: Outcome | null,
): ChoiceNotice | null {
  if (reason !== null && (reason.kind !== "busy" || outcome === null)) return noticeOf(reason);
  return outcome === null ? null : { kind: "line", ...outcome };
}
