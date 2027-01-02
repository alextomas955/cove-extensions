import type { WaitingCount } from "../../wire";

export interface Amount {
  readonly count: number;
  /** More can wait than the count says. */
  readonly atLeast: boolean;
}

/** The files that are not listed count as one, because Cove does not know how many there are. */
export function filesWaiting({
  files,
  hasUnlistedFiles,
}: Pick<WaitingCount, "files" | "hasUnlistedFiles">): Amount {
  return { count: files + (hasUnlistedFiles ? 1 : 0), atLeast: hasUnlistedFiles };
}

export function somethingWaits(waiting: WaitingCount): boolean {
  return filesWaiting(waiting).count + (waiting.downloads ?? 0) > 0;
}
