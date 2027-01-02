import { STATUS_LABELS } from "../../common/lib/statusLabels";
import type { RenamerStatus, ScanRow } from "../../wire";
import { inFlightOverflowLabel } from "./libraryScan";

type Variant = "amber" | "gray" | "red";

export interface Badge {
  readonly label: string;
  readonly variant: Variant;
}

export type Badgeable = Pick<
  ScanRow,
  "status" | "bucket" | "suffixed" | "sanitized" | "inFlightPathOverflow"
>;

// Amber where none is named.
const VARIANTS: Partial<Record<RenamerStatus, Variant>> = {
  noOp: "gray",
  skipCancelled: "gray",
  failed: "red",
  // The copy read back different from its source.
  skipVerifyFailed: "red",
};

// For a status from a server newer than this bundle.
const UNKNOWN_STATUS: Badge = { label: "Unrecognised status", variant: "amber" };

function statusBadge(status: RenamerStatus): Badge | null {
  if (status === "rename" || status === "move") return null;
  return status in STATUS_LABELS
    ? { label: STATUS_LABELS[status], variant: VARIANTS[status] ?? "amber" }
    : UNKNOWN_STATUS;
}

const SEVERITY: readonly Variant[] = ["red", "amber", "gray"];

export function mostSeriousFirst(badges: readonly Badge[]): Badge[] {
  return [...badges].sort((a, b) => SEVERITY.indexOf(a.variant) - SEVERITY.indexOf(b.variant));
}

/** A skipped row did nothing, so its two flags mean nothing. */
export function badgesFor(item: Badgeable): Badge[] {
  const badges: Badge[] = [];
  const badge = statusBadge(item.status);
  if (badge !== null) badges.push(badge);
  if (item.bucket === "willChange") {
    if (item.suffixed) badges.push({ label: "Number added", variant: "amber" });
    if (item.sanitized) badges.push({ label: "Characters changed", variant: "amber" });
  }
  const overflow = inFlightOverflowLabel(item);
  if (overflow !== null) badges.push({ label: overflow, variant: "red" });
  return badges;
}
