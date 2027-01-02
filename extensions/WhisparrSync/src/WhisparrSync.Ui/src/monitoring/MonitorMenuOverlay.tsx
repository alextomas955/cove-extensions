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
import { MONITOR_ACTIONS, type MonitorActionId } from "./monitorActions";
import {
  entityProfileDetail,
  MONITOR_SCOPE_FACT,
  MONITOR_SCOPE_VALUE,
  searchNameDetail,
} from "./monitoringCopy";
import { menuState, type MenuReason, type MonitorMenu, type MonitorMenuItem } from "./monitorMenu";
import type { useMonitoring } from "./useMonitoring";

export const MONITOR_ITEM_ICON: Record<MonitorActionId, RowIcon> = {
  monitorNewReleases: VERB_GLYPH.monitorNewReleases,
  monitorAllScenes: VERB_GLYPH.monitorBackCatalogue,
  unmonitor: VERB_GLYPH.unmonitor,
  syncScenes: VERB_GLYPH.sync,
  searchAllMonitored: VERB_GLYPH.search,
  searchName: VERB_GLYPH.searchName,
  qualityProfile: VERB_GLYPH.qualityProfile,
};

type MenuChoice = ChoiceRow & { readonly item: MonitorMenuItem };

/** What Whisparr has for the entity now, which some rows state. */
interface Held {
  readonly profileName: string | null;
  readonly searchName: string;
}

function detailOf(id: MonitorActionId, { profileName, searchName }: Held): string {
  switch (id) {
    case "qualityProfile":
      return entityProfileDetail(profileName);
    case "searchName":
      return searchNameDetail(searchName);
    default:
      return MONITOR_ACTIONS[id].detail;
  }
}

function choiceOf(item: MonitorMenuItem, held: Held): MenuChoice {
  return {
    key: item.id,
    label: MONITOR_ACTIONS[item.id].label,
    icon: MONITOR_ITEM_ICON[item.id],
    detail: detailOf(item.id, held),
    reason: item.reason,
    checked: item.selected,
    startsGroup: MONITOR_ACTIONS[item.id].startsGroup,
    belowLink: item.id === "unmonitor",
    item,
  };
}

function noticeOf({ kind, sentence }: MenuReason): ChoiceNotice {
  return kind === "problem"
    ? { kind: "box", tone: "problem", text: noticeTextOf(sentence) }
    : { kind: "line", mark: kind === "busy" ? "busy" : null, sentence };
}

/**
 * A problem that takes the rows away outranks the last press's answer, because its box holds the
 * way out.
 */
function menuNotice(reason: MenuReason | null, outcome: Outcome | null): ChoiceNotice | null {
  if (reason !== null && (reason.kind !== "busy" || outcome === null)) return noticeOf(reason);
  return outcome === null ? null : { kind: "line", ...outcome };
}

export function MonitorMenuOverlay({
  name,
  menu,
  profileName,
  monitoring: { view, read, readRefused, readAgain },
  readFailed,
  outcome,
  canChange,
  anchor,
  onChoose,
}: Readonly<{
  name: string;
  menu: MonitorMenu;
  /** The quality profile the entity has in Whisparr, or null where Cove did not read its name. */
  profileName: string | null;
  monitoring: ReturnType<typeof useMonitoring>;
  /** The read failed with no answer before it. */
  readFailed: boolean;
  outcome: Outcome | null;
  canChange: boolean;
  anchor: ComponentProps<typeof ChoiceOverlay>["anchor"];
  /** Null for a press on what is no row, which closes the menu. */
  onChoose: (item: MonitorMenuItem | null) => void;
}>) {
  // The rows show the scope, and an account that cannot change Whisparr is offered none.
  const scopeOnly = !canChange && view?.monitored === true ? view.scope : null;

  const held = { profileName, searchName: view?.searchName ?? "" };

  return (
    <ChoiceOverlay<MenuChoice>
      name={name}
      state={readRefused ? null : menuState(view, readFailed)}
      rows={menu.items.map((item) => choiceOf(item, held))}
      whisparrUrl={view?.whisparrUrl}
      notice={menuNotice(menu.reason, outcome)}
      tryAgain={
        menu.offersReadAgain
          ? { reason: read.reading ? WAITING_FOR_WHISPARR : null, onPress: readAgain }
          : null
      }
      anchor={anchor}
      onChoose={(choice) => onChoose(choice?.item ?? null)}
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
