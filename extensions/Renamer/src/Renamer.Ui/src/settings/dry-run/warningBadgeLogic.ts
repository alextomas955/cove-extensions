import { STATUS_LABELS } from "../../common/lib/statusLabelsLogic";
import type { RenamerStatus, ScanRow } from "../../wire";
import { inFlightOverflowLabel } from "./dryRunLogic";

type Variant = "amber" | "gray" | "red";

/** One rendered pill. Read-only because the badge for an unknown status is a shared constant. */
export interface Badge {
  readonly label: string;
  readonly variant: Variant;
}

export type Badgeable = Pick<
  ScanRow,
  "status" | "bucket" | "suffixed" | "sanitized" | "inFlightPathOverflow"
>;

// The colour of a status badge, amber where none is named.
const VARIANTS: Partial<Record<RenamerStatus, Variant>> = {
  noOp: "gray",
  skipCancelled: "gray",
  failed: "red",
  // The copy read back different, so the destination or the transport is suspect.
  skipVerifyFailed: "red",
};

// A status the running server grew after this bundle shipped still reads as attention, labelled
// rather than left bare.
const UNKNOWN_STATUS: Badge = { label: "Unrecognised status", variant: "amber" };

function statusBadge(status: RenamerStatus): Badge | null {
  if (status === "rename" || status === "move") return null;
  return status in STATUS_LABELS
    ? { label: STATUS_LABELS[status], variant: VARIANTS[status] ?? "amber" }
    : UNKNOWN_STATUS;
}

/**
 * One badge per warning kind. Only an acting row reads the suffixed and sanitized advisories, since a
 * skipped row ran nothing.
 */
export function badgesFor(item: Badgeable): Badge[] {
  const badges: Badge[] = [];
  const badge = statusBadge(item.status);
  if (badge !== null) badges.push(badge);
  if (item.bucket === "willChange") {
    if (item.suffixed) badges.push({ label: "Numbered to avoid a clash", variant: "amber" });
    if (item.sanitized) badges.push({ label: "Cleaned for the filesystem", variant: "amber" });
  }
  const overflow = inFlightOverflowLabel(item);
  if (overflow !== null) badges.push({ label: overflow, variant: "red" });
  return badges;
}
