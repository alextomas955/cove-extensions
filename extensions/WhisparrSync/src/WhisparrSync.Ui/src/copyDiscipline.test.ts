import { describe, expect, it } from "vitest";

import * as copy from "./common/ui/copy";
import * as libraryCopy from "./library/libraryCopy";
import * as missingCopy from "./missing/missingCopy";
import * as monitoringCopy from "./monitoring/monitoringCopy";
import * as sceneCopy from "./scene/sceneCopy";
import * as settingsCopy from "./settings/settingsCopy";

// Whisparr's API models a scene as a movie. That model must not reach a user, so none of these
// words may appear in shipped copy.
const MODEL_SPLIT_VOCABULARY = ["movie", "series", "episode", "season"];

// Phrasings no sentence may use. They name a generic failure where the product owes a
// specific one, or advise changing which version is installed.
const FORBIDDEN_ANYWHERE = [
  "unsupported",
  "not supported",
  "upgrade to",
  "upgrade your",
  "migrate",
  "migrating",
  "downgrade",
  "newer version",
  "older version",
];

const NAMES = { provider: "the source", kind: "studio", entity: "the entity" } as const;

// Every string constant each copy module exports, and the reasons of the Missing tab's grid with
// their names filled in. The other sentence-building functions are skipped. A new copy module is
// spread in here, or none of these checks reads it.
const CONSTANTS: [string, string][] = Object.entries({
  ...copy,
  ...libraryCopy,
  ...missingCopy,
  ...Object.fromEntries(
    Object.entries(missingCopy.GRID_SENTENCE).map(([kind, sentence]) => [kind, sentence(NAMES)]),
  ),
  ...monitoringCopy,
  ...sceneCopy,
  ...settingsCopy,
}).flatMap(([name, value]) =>
  typeof value === "string" ? [[name, value] as [string, string]] : [],
);

function contains(sentence: string, phrase: string): boolean {
  return new RegExp(`\\b${phrase}`, "i").test(sentence);
}

describe("neither metadata source is named in the copy", () => {
  // Which source answers follows the connected instance's own metadata source, so a name written
  // into a sentence is wrong for an instance reading the other. The server names the source it read
  // a page from, and the surface renders that; no sentence here may carry one.
  const SOURCE_NAMES = ["StashDB", "ThePornDB"];

  it("names neither source in any copy constant", () => {
    for (const [name, sentence] of CONSTANTS) {
      for (const source of SOURCE_NAMES) {
        expect(sentence.includes(source), `${name} names ${source}`).toBe(false);
      }
    }
  });
});

describe("Whisparr's own entity model never reaches a user's eyes", () => {
  it("keeps the model-split vocabulary out of every copy constant", () => {
    for (const [name, sentence] of CONSTANTS) {
      for (const word of MODEL_SPLIT_VOCABULARY) {
        expect(contains(sentence, word), `${name} names "${word}"`).toBe(false);
      }
    }
  });
});

describe("no sentence names a generic failure or advises a different version", () => {
  it("keeps the forbidden phrasings out of every copy constant", () => {
    for (const [name, sentence] of CONSTANTS) {
      for (const phrase of FORBIDDEN_ANYWHERE) {
        expect(contains(sentence, phrase), `${name} says "${phrase}"`).toBe(false);
      }
    }
  });
});
