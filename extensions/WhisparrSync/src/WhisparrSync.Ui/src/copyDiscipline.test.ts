// Every expectation below is transcribed by hand from the spec. One computed from the module it
// checks would agree with itself and report nothing.
import { describe, expect, it } from "vitest";

import * as copy from "./common/ui/copy";
import * as libraryCopy from "./library/libraryCopy";
import * as monitoringCopy from "./monitoring/monitoringCopy";
import * as sceneCopy from "./scene/sceneCopy";
import * as settingsCopy from "./settings/settingsCopy";

// Whisparr's API models a scene as a movie. That model must not reach a user, so none of these
// words may appear in shipped copy.
const MODEL_SPLIT_VOCABULARY = ["movie", "series", "episode", "season"];

// Phrasings the spec forbids outright. They name a generic failure where the product owes a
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

// Every string constant each copy module exports. The sentence-building functions are skipped. A
// new copy module is spread in here, or none of these checks reads it.
const CONSTANTS: [string, string][] = Object.entries({
  ...copy,
  ...libraryCopy,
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
    expect(CONSTANTS.length).toBeGreaterThan(0);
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

describe("a count reads the same wherever it is rendered", () => {
  // Hand-transcribed. An expectation computed from the module would always agree with it.
  it("groups every three digits and leaves shorter numbers alone", () => {
    expect(copy.groupThousands(0)).toBe("0");
    expect(copy.groupThousands(1)).toBe("1");
    expect(copy.groupThousands(999)).toBe("999");
    expect(copy.groupThousands(1000)).toBe("1,000");
    expect(copy.groupThousands(1648)).toBe("1,648");
  });

  it("groups a library-scale figure", () => {
    expect(copy.groupThousands(5898)).toBe("5,898");
    expect(copy.groupThousands(1234567)).toBe("1,234,567");
  });
});

describe("the sentences for a list short of the source's", () => {
  it("say none rather than 0 where Whisparr has no scene yet", () => {
    expect(copy.catalogueShortfall(12, 1340)).toBe(
      "Whisparr has 12 of about 1,340 scenes for {entity}.",
    );
    expect(copy.catalogueShortfall(0, 1340)).toBe(
      "Whisparr has none of the about 1,340 scenes for {entity}.",
    );
  });

  it("state the one figure there is where the source gave no count", () => {
    expect(copy.catalogueAddProgress(1, null)).toBe(
      "Whisparr has 1 scene for {entity} so far. This can take several minutes. The list updates by itself.",
    );
  });
});

describe("the sentence for videos that cannot be matched agrees with their number", () => {
  it.each([
    [
      { count: 40, total: 153 },
      "40 of your 153 videos have no {provider} ID. Cove cannot match them, so some of them can show here as missing.",
    ],
    [
      { count: 1, total: 153 },
      "1 of your 153 videos has no {provider} ID. Cove cannot match it, so it can show here as missing.",
    ],
    [
      { count: 1, total: 1 },
      "1 of your 1 video has no {provider} ID. Cove cannot match it, so it can show here as missing.",
    ],
  ])("%o", (videos, sentence) => {
    expect(copy.unmatchedVideosLine(videos)).toBe(sentence);
  });
});

describe("a connection failure reads the same on the test and on the setup check", () => {
  it("names the address where one is known", () => {
    expect(settingsCopy.connectionFailure("unreachable", "http://whisparr:6969")).toBe(
      "Whisparr did not answer at http://whisparr:6969. Check that it is running.",
    );
    expect(settingsCopy.connectionFailure("unreachable", "http://localhost:6969")).toBe(
      "Cove could not reach Whisparr at http://localhost:6969. That address is the computer or container Cove runs in. If Whisparr runs in another one, enter its container name or IP address.",
    );
    expect(settingsCopy.connectionFailure("notWhisparr", "http://whisparr:6969")).toBe(
      "http://whisparr:6969 is not the Whisparr API. Check the address and any URL base.",
    );
  });

  it("reads as a whole sentence where no address is known", () => {
    expect(settingsCopy.connectionFailure("unreachable", null)).toBe(
      "Cove could not reach Whisparr. Start Whisparr, or correct the address.",
    );
    expect(settingsCopy.SETUP_FAILURE.notWhisparr).toBe(
      "The Whisparr address is not the Whisparr API. Check the address and any URL base.",
    );
  });
});

describe("the last sync line carries the job's own summary", () => {
  it("ends on one period whether or not the summary ends on one", () => {
    expect(settingsCopy.syncResultSentence("120 scenes added, 4 refused by Whisparr.")).toBe(
      "120 scenes added, 4 refused by Whisparr.",
    );
    expect(settingsCopy.syncResultSentence("120 scenes added")).toBe("120 scenes added.");
  });
});

describe("the whole-catalogue confirmation names the figure and what it costs", () => {
  it("names how many scenes the list holds, grouped, and that each one downloads", () => {
    expect(copy.monitorAllConfirmation(1665)).toBe(
      "Whisparr monitors all 1,665 scenes in this list, across every page, and downloads each one when your indexers offer it.",
    );
  });

  it("reads as one scene at one, so the wording assumes no plural", () => {
    expect(copy.monitorAllConfirmation(1)).toBe(
      "Whisparr monitors the 1 scene in this list and downloads it when your indexers offer it.",
    );
  });
});

describe("a folder Whisparr could not be shown to hold names what was asked", () => {
  // A composer that dropped the path would still read as a complete sentence.
  it("names every path the instance was asked about", () => {
    const sentence = settingsCopy.folderAgreementTriedSentence(["/data/media", "/mnt/media"]);

    expect(sentence).toContain("/data/media");
    expect(sentence).toContain("/mnt/media");
  });

  it("says a folder was asked about at all where nothing was", () => {
    expect(settingsCopy.folderAgreementTriedSentence([]).length).toBeGreaterThan(0);
  });

  it("counts the paths on the disclosure that holds them", () => {
    expect(settingsCopy.folderAgreementTriedSummary(3)).toContain("3");
  });
});

describe("the selection count reads at zero, one and many", () => {
  it("names the number and nothing that has to agree with it", () => {
    // No noun after the number, matching the host selection bar's wording, so there is no plural
    // form to disagree with the count.
    expect(copy.selectionCount(0)).toBe("0 selected");
    expect(copy.selectionCount(1)).toBe("1 selected");
    expect(copy.selectionCount(2)).toBe("2 selected");
  });
});

describe("a video selection's titles agree with its count", () => {
  it("names one scene and many", () => {
    expect(sceneCopy.sceneBatchTitle("exclude", 1)).toBe("Exclude 1 scene");
    expect(sceneCopy.sceneBatchTitle("exclude", 1200)).toBe("Exclude 1,200 scenes");
    expect(sceneCopy.sceneBatchTitle("removeExclusion", 2)).toBe("Remove exclusion of 2 scenes");
  });
});
