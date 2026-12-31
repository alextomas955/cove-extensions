import { expect, test } from "vitest";

import { STUCK_SCENE } from "../../common/lib/testAnswers";
import type { StuckDownloadScene } from "../../wire";
import { matchedWords } from "./matchedWords";

/** The name with each marked part in brackets. */
const marked = (name: string, scene: Partial<StuckDownloadScene> = {}) =>
  matchedWords(name, { ...STUCK_SCENE, ...scene })
    .map(({ text, matched }) => (matched ? `[${text}]` : text))
    .join("");

test.each([
  ["Harbor.Lane.24.05.17.Mara.Quill.1080p", "[Harbor.Lane.24.05.17.Mara.Quill].1080p"],
  ["harborlane 17-05-2024 maraquill", "[harborlane 17-05-2024 maraquill]"],
  ["Mara Smith - Rooftop", "[Mara] Smith - [Rooftop]"],
  ["Other.Studio.23.05.17.Someone", "Other.Studio.23.05.17.Someone"],
  ["(Quill)", "([Quill])"],
])("%s shares the words in brackets with the scene", (name, expected) => {
  expect(marked(name)).toBe(expected);
});

test("a short word of the title is marked only as part of the whole title", () => {
  const scene = { title: "In the Air", performers: [] };

  expect(marked("the.Best.of.the.Rest", scene)).toBe("the.Best.of.the.Rest");
  expect(marked("x.In.The.Air.x", scene)).toBe("x.[In.The.Air].x");
});

test("an accent makes no difference", () => {
  expect(marked("Zoe.Andre", { performers: ["Zoé André"] })).toBe("[Zoe.Andre]");
});

test("a scene of which Whisparr names little marks nothing by accident", () => {
  const scene = { title: "?", studioName: null, releaseDate: null, performers: [] };

  expect(marked("Harbor.Lane.24.05.17", scene)).toBe("Harbor.Lane.24.05.17");
});

test("each part says where in the name it starts", () => {
  const name = "Mara Smith - Rooftop";

  expect(matchedWords(name, STUCK_SCENE).every(({ at, text }) => name.startsWith(text, at))).toBe(
    true,
  );
});
