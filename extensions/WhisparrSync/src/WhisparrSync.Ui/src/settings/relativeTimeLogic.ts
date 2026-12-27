import { dateSentence, hoursAgo, JUST_NOW, minutesAgo } from "./settingsCopy";

const SECOND_MS = 1000;
const MINUTE_MS = 60 * SECOND_MS;
const HOUR_MS = 60 * MINUTE_MS;

const DAY_MS = 24 * HOUR_MS;

/** An instant in the future reads as just now, because a clock a few seconds ahead is ordinary. */
export function describeInstant(iso: string, nowMs: number): string {
  const at = Date.parse(iso);
  const elapsed = nowMs - at;
  if (elapsed >= DAY_MS) {
    // The user's calendar day, not UTC's.
    const when = new Date(at);
    return dateSentence(when.getDate(), when.getMonth(), when.getFullYear());
  }

  if (elapsed < MINUTE_MS) {
    return JUST_NOW;
  }
  if (elapsed < HOUR_MS) {
    return minutesAgo(Math.floor(elapsed / MINUTE_MS));
  }
  return hoursAgo(Math.floor(elapsed / HOUR_MS));
}
