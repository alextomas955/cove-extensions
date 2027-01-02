import type { WaitingCount } from "../../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import { counted, downloadsNeedADecision, groupThousands } from "../../common/ui/copy.ts";
import { filesWaiting, type Amount } from "./amount.ts";

export const WAITING_TITLE = "Waiting for you";

export const WAITING_LISTS = "Lists on this page";

export const WAITING_ALL_DONE = "All done";

export const WAITING_LIST_NOT_READ = "Cove could not read this list";

export const WAITING_NOT_READ = "Cove could not read what is waiting for you";

const DOWNLOADS_NOT_READ = "Cove could not read the downloads.";

export function filesNotImported({ count, atLeast }: Amount): string {
  return `${atLeast ? "At least " : ""}${counted(count, "file")} not imported`;
}

export function howManyWait({ count, atLeast }: Amount): string {
  return `${atLeast ? "At least " : ""}${groupThousands(count)} waiting`;
}

export function whatIsWaiting(waiting: WaitingCount): string {
  const files = filesWaiting(waiting);
  const notImported = filesNotImported(files);
  if (waiting.downloads === null) return `${notImported}. ${DOWNLOADS_NOT_READ}`;
  if (waiting.downloads === 0) return notImported;
  const downloads = downloadsNeedADecision(waiting.downloads);
  return files.count === 0 ? downloads : `${downloads}, ${notImported.replace(/^At/, "at")}`;
}
