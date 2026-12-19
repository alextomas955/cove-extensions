/**
 * The glyph each Whisparr verb is drawn with, wherever it is offered.
 *
 * One verb keeps one glyph across the entity menu, the scene batch overlay, a catalogue card, the
 * catalogue toolbar and the selection bar. A surface maps its own row keys onto these names rather
 * than naming an icon, so a verb cannot pick up a second shape on one surface.
 *
 * A verb that produces a state takes that state's own mark: pressing `Monitor` is what makes an
 * entity `Monitored`, and a reader meets the two a tab apart. The tint is what separates them - a
 * state is tinted by what it means and a verb by the surface it sits on.
 *
 * A scope is here too, because choosing one carries the monitor gesture out.
 */
import { CalendarClock, FileCheck2, Library, Plus, RefreshCw, Search, Undo2 } from "lucide-react";

import type { RowIcon } from "./ChoiceOverlay";
import { StateGlyph } from "./StateGlyph";
import type { WhisparrEntityState } from "../../wire";
import { STATE_VOCABULARY } from "./stateVocabularyLogic";

export type WhisparrVerb =
  | "add"
  | "monitor"
  | "unmonitor"
  | "search"
  | "exclude"
  | "removeExclusion"
  | "refresh"
  | "reflectOwned"
  | "monitorNewReleases"
  | "monitorBackCatalogue";

// Hidden from assistive technology in the one place a verb becomes a glyph, because every surface
// draws the verb's own name beside it.
function decorative(Icon: typeof Plus): RowIcon {
  return function VerbGlyph({ className }: Readonly<{ className?: string }>) {
    return <Icon className={className} aria-hidden="true" />;
  };
}

// Drawn as the state itself draws, filled or not, so a verb and its state are one shape.
function stateMark(state: WhisparrEntityState): RowIcon {
  const iconKey = STATE_VOCABULARY[state].iconKey;
  return function StateVerbGlyph({ className }: Readonly<{ className?: string }>) {
    return <StateGlyph iconKey={iconKey} className={className} />;
  };
}

/**
 * Total by type, so a verb added later fails the build rather than drawing no glyph.
 *
 * Two verbs share a glyph only where they are the same gesture at a different scope: adding one
 * scene and adding every missing one, searching one scene and searching every monitored one.
 */
export const VERB_GLYPH: Record<WhisparrVerb, RowIcon> = {
  add: decorative(Plus),
  monitor: stateMark("monitored"),
  unmonitor: stateMark("unmonitored"),
  search: decorative(Search),
  exclude: stateMark("excluded"),
  removeExclusion: decorative(Undo2),
  refresh: decorative(RefreshCw),
  reflectOwned: decorative(FileCheck2),
  monitorNewReleases: decorative(CalendarClock),
  monitorBackCatalogue: decorative(Library),
};
