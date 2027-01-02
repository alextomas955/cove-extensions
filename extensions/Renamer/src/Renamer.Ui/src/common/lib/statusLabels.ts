import type { RenamerStatus } from "../../wire";

/** The rename confirmation lists its reasons in this order. */
export const STATUS_LABELS: Record<Exclude<RenamerStatus, "rename" | "move">, string> = {
  skipGated: "A required field is empty",
  skipNotOrganized: "Not organized",
  skipKindOff: "This kind is excluded in Renamer's settings",
  skipCollision: "No free name found",
  skipExcluded: "An exclude rule matched",
  skipRuleTimedOut: "A regex rule timed out",
  skipMissingSource: "File missing on disk",
  skipUnanchored: "File is outside your Cove library",
  skipRootMissing: "The rule's destination folder is not available",
  skipNotAllowed: "Destination is outside its library path",
  skipTooLong: "Path too long",
  skipLocked: "File in use",
  skipPermissionDenied: "Permission denied",
  skipVerifyFailed: "Copy did not verify",
  skipCancelled: "Cancelled",
  skipNoSpace: "Not enough free space",
  failed: "Failed and rolled back",
  noOp: "No change needed",
};
