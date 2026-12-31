/**
 * One verb keeps one glyph wherever it is offered. A verb that produces a state takes that state's
 * own mark.
 */
import {
  CalendarClock,
  FileCheck2,
  FileSearch,
  Library,
  Plus,
  RefreshCw,
  Search,
  SlidersHorizontal,
  TextSearch,
  Undo2,
} from "lucide-react";

import type { RowIcon } from "./ChoiceOverlay";
import { StateGlyph } from "./StateGlyph";
import type { WhisparrEntityState } from "../../wire";
import { STATE_VOCABULARY } from "./stateVocabulary";

export type WhisparrVerb =
  | "add"
  | "monitor"
  | "unmonitor"
  | "search"
  | "searchBetterFiles"
  | "exclude"
  | "removeExclusion"
  | "refresh"
  | "linkFiles"
  | "monitorNewReleases"
  | "monitorBackCatalogue"
  | "searchName"
  | "qualityProfile";

// Every surface states the verb's own name with it.
function decorative(Icon: typeof Plus): RowIcon {
  return function VerbGlyph({ className }: Readonly<{ className: string }>) {
    return <Icon className={className} aria-hidden="true" />;
  };
}

function stateMark(state: WhisparrEntityState): RowIcon {
  const iconKey = STATE_VOCABULARY[state].iconKey;
  return function StateVerbGlyph({ className }: Readonly<{ className: string }>) {
    return <StateGlyph iconKey={iconKey} className={className} />;
  };
}

/** Two verbs share a glyph only where they are the same action at a different scope. */
export const VERB_GLYPH: Record<WhisparrVerb, RowIcon> = {
  add: decorative(Plus),
  monitor: stateMark("monitored"),
  unmonitor: stateMark("unmonitored"),
  search: decorative(Search),
  searchBetterFiles: decorative(FileSearch),
  exclude: stateMark("excluded"),
  removeExclusion: decorative(Undo2),
  refresh: decorative(RefreshCw),
  linkFiles: decorative(FileCheck2),
  monitorNewReleases: decorative(CalendarClock),
  monitorBackCatalogue: decorative(Library),
  searchName: decorative(TextSearch),
  qualityProfile: decorative(SlidersHorizontal),
};
