import type { RenamerStatus } from "../../wire";

/**
 * What a user reads for each status that leaves a file alone. Keyed on the generated wire union, so a
 * status the server grows fails this build until it has a label.
 *
 * Declaration order is the order the rename confirmation lists its reasons in.
 */
export const STATUS_LABELS: Record<Exclude<RenamerStatus, "rename" | "move">, string> = {
  skipGated: "Needs a required field",
  skipNotOrganized: "Not organized",
  skipKindOff: "This kind is excluded in Renamer's settings",
  skipCollision: "Name conflict",
  skipExcluded: "An exclude rule matched",
  skipRuleTimedOut: "A regex rule timed out",
  skipMissingSource: "File missing on disk",
  skipUnanchored: "File is outside your Cove library",
  skipRootMissing: "The rule's destination folder is not available",
  skipNotAllowed: "Destination outside its own root",
  skipTooLong: "Path too long",
  skipLocked: "File in use",
  skipPermissionDenied: "Permission denied",
  skipVerifyFailed: "Copy did not verify",
  skipCancelled: "Cancelled",
  skipNoSpace: "Not enough free space",
  failed: "Failed and rolled back",
  noOp: "No change needed",
};
