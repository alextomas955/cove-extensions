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

export function thingsWaiting(waiting: WaitingCount): Amount {
  const files = filesWaiting(waiting);
  return {
    count: files.count + (waiting.downloads ?? 0),
    atLeast: files.atLeast || waiting.downloads === null,
  };
}
