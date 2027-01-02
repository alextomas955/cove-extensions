import type { RefObject } from "react";

import type { ReleasesPlace } from "../common/lib/useReleases";
import type { MissingCard } from "../wire";

export type CardReleases = Extract<ReleasesPlace, { readonly on: "card" }>;

/** The card whose releases are open. The dialog outlives the control, which goes once a download shows. */
export interface ReleaseChoice {
  readonly card: MissingCard;
  readonly returnFocusTo: RefObject<HTMLElement | null>;
}

export type ChooseRelease = (
  card: ReleaseChoice["card"],
  returnFocusTo: ReleaseChoice["returnFocusTo"],
) => void;
