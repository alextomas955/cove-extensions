/**
 * Marks the words of a download's name that the scene has too, so a user can compare the two at a
 * glance. It only helps to read. Nothing is decided by it.
 */
import type { StuckDownloadScene } from "../../wire";

export interface NamePart {
  /** Its first character in the name. */
  readonly at: number;
  readonly text: string;
  readonly matched: boolean;
}

// A shorter word of a title, such as "the", says nothing about the scene.
const SHORTEST_TITLE_WORD = 4;
const SHORTEST_NAME_WORD = 3;

const plain = (text: string) => text.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();

const wordsOf = (text: string) =>
  plain(text)
    .split(/[^\p{L}\p{N}]+/u)
    .filter((word) => word !== "");

function datesOf(releaseDate: string | null): string[] {
  const read = /^(\d\d)(\d\d)-(\d\d)-(\d\d)$/.exec(releaseDate ?? "");
  if (read === null) return [];
  const [, century, year, month, day] = read;
  return [year, `${century}${year}`].flatMap((y) => [
    `${y}${month}${day}`,
    `${day}${month}${y}`,
    `${month}${day}${y}`,
  ]);
}

/** @returns the name in parts, in order, with every character of it */
export function matchedWords(name: string, scene: StuckDownloadScene): NamePart[] {
  const { title, studioName, performers } = scene;
  const whole = new Set([
    ...[title, studioName ?? "", ...performers].map((text) => wordsOf(text).join("")),
    ...datesOf(scene.releaseDate),
  ]);
  whole.delete("");
  const single = new Set([
    ...[title, studioName ?? ""]
      .flatMap(wordsOf)
      .filter((word) => word.length >= SHORTEST_TITLE_WORD),
    ...performers.flatMap(wordsOf).filter((word) => word.length >= SHORTEST_NAME_WORD),
  ]);

  // Words at the even places, and what stands between them at the odd ones.
  const pieces = name.split(/([^\p{L}\p{N}]+)/u);
  const words = pieces.filter((_, at) => at % 2 === 0).map(plain);
  const longest = Math.max(1, ...[...whole].map((text) => text.length));
  const matched = words.map((word) => single.has(word));
  words.forEach((_, from) => {
    let joined = "";
    for (let to = from; to < words.length && joined.length <= longest; to += 1) {
      joined += words[to] ?? "";
      if (whole.has(joined)) matched.fill(true, from, to + 1);
    }
  });

  const parts: { at: number; text: string; matched: boolean }[] = [];
  let start = 0;
  pieces.forEach((text, at) => {
    if (text === "") return;
    const word = Math.floor(at / 2);
    const isMatched =
      at % 2 === 0
        ? (matched[word] ?? false)
        : (matched[word] ?? false) && (matched[word + 1] ?? false);
    const last = parts.at(-1);
    if (last?.matched === isMatched) last.text += text;
    else parts.push({ at: start, text, matched: isMatched });
    start += text.length;
  });
  return parts;
}
