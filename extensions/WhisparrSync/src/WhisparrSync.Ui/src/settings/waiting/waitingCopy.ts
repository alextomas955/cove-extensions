import type { WaitingCount } from "../../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import { counted, groupThousands } from "../../common/ui/copy.ts";
import { filesWaiting, type Amount } from "./amount.ts";

export const WAITING_TITLE = "Waiting for you";

export const WAITING_LISTS = "Lists on this page";

export const WAITING_ALL_DONE = "All done";

export const WAITING_LIST_NOT_READ = "Cove could not read this list";

export const WAITING_NOT_READ = "Cove could not read what is waiting for you";

const DOWNLOADS_NOT_READ = "Cove could not read the downloads.";

function amountOf({ count, atLeast }: Amount, noun: string): string {
  return `${atLeast ? "At least " : ""}${counted(count, noun)}`;
}

export function things(amount: Amount): string {
  return amountOf(amount, "thing");
}

export function thingsAreWaiting(amount: Amount): string {
  return `${things(amount)} ${amount.count === 1 ? "is" : "are"} waiting for you`;
}

export function filesNotImported(amount: Amount): string {
  return `${amountOf(amount, "file")} not imported`;
}

export function howManyWait({ count, atLeast }: Amount): string {
  return `${atLeast ? "At least " : ""}${groupThousands(count)} waiting`;
}

export function whatIsWaiting(waiting: WaitingCount): string {
  const files = filesWaiting(waiting);
  const notImported = filesNotImported(files);
  if (waiting.downloads === null) return `${notImported}. ${DOWNLOADS_NOT_READ}`;
  if (waiting.downloads === 0) return notImported;
  const downloads = counted(waiting.downloads, "download");
  return files.count === 0 ? downloads : `${downloads}, ${notImported.replace(/^At/, "at")}`;
}
