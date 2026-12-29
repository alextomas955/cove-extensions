import {
  MARKER_DOWNLOADED,
  MARKER_NOT_LINKED,
  STATE_EXCLUDED,
  STATE_MONITORED,
  STATE_NOT_ADDED,
  STATE_STATUS_UNKNOWN,
  STATE_UNMONITORED,
} from "./copy";
import type { WhisparrEntityState } from "../../wire";
import type { GlyphKey } from "./StateGlyph";

type Variant = "accent" | "amber" | "red" | "green" | "cyan" | "violet" | "gray";

export interface StateDescription {
  /** A key and not the glyph, because this module is pure. */
  readonly iconKey: GlyphKey;
  readonly label: string;
  readonly variant: Variant;
}

/**
 * No two entries here or among the markers share a glyph or a tint. Having a file is not a state: a
 * monitored entity stays monitored once its file lands, and {@link FILE_MARKER} reports the file.
 */
export const STATE_VOCABULARY: Record<WhisparrEntityState, StateDescription> = {
  monitored: { iconKey: "bookmark", label: STATE_MONITORED, variant: "green" },
  unmonitored: { iconKey: "bookmarkMinus", label: STATE_UNMONITORED, variant: "gray" },
  notAdded: { iconKey: "circleDashed", label: STATE_NOT_ADDED, variant: "cyan" },
  excluded: { iconKey: "ban", label: STATE_EXCLUDED, variant: "red" },
  statusUnknown: { iconKey: "circleQuestion", label: STATE_STATUS_UNKNOWN, variant: "amber" },
};

/**
 * Drawn beside a state, never instead of one. It has no tint, because in a pill it reads as one
 * more state.
 */
export const FILE_MARKER: Omit<StateDescription, "variant"> = {
  iconKey: "hardDrive",
  label: MARKER_DOWNLOADED,
};

/** Not a state: Cove has no ID Whisparr could name the entity by, so Whisparr was never asked. */
export const NOT_LINKED_MARKER: StateDescription = {
  iconKey: "unlink",
  label: MARKER_NOT_LINKED,
  variant: "violet",
};
