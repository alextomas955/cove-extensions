// Every expectation below is transcribed by hand from the spec. One computed from the module it
// checks would agree with itself and report nothing.
import { describe, expect, it } from "vitest";

import * as copy from "./common/ui/copy";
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
const CONSTANTS: [string, string][] = Object.entries({ ...copy, ...settingsCopy }).flatMap(
  ([name, value]) => (typeof value === "string" ? [[name, value] as [string, string]] : []),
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

describe("the count line says whether its total is a count or a floor", () => {
  it("marks a total the provider will not serve past, and leaves a real one unmarked", () => {
    expect(copy.countLine(1, 40, 10000, true).endsWith("+")).toBe(true);
    expect(copy.countLine(1, 40, 272, false).endsWith("+")).toBe(false);
  });

  it("names the range and the total, grouped as every other count is", () => {
    expect(copy.countLine(41, 80, 272, false)).toBe("41–80 of 272");
    expect(copy.countLine(1001, 1040, 10000, true)).toBe("1,001–1,040 of 10,000+");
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
    expect(copy.connectionFailure("unreachable", "http://whisparr:6969")).toBe(
      "Cove could not reach Whisparr at http://whisparr:6969. Start Whisparr, or correct the address.",
    );
    expect(copy.connectionFailure("unreachable", "http://localhost:6969")).toBe(
      "Cove could not reach Whisparr at http://localhost:6969. That address is the computer or container Cove runs in. If Whisparr runs in another one, enter its container name or IP address.",
    );
    expect(copy.connectionFailure("notWhisparr", "http://whisparr:6969")).toBe(
      "http://whisparr:6969 is not the Whisparr API. Check the address and any URL base.",
    );
  });

  it("reads as a whole sentence where no address is known", () => {
    expect(copy.connectionFailure("unreachable", null)).toBe(
      "Cove could not reach Whisparr. Start Whisparr, or correct the address.",
    );
    expect(copy.SETUP_FAILURE.notWhisparr).toBe(
      "The Whisparr address is not the Whisparr API. Check the address and any URL base.",
    );
  });
});

describe("the last sync line carries the job's own summary", () => {
  it("ends on one period whether or not the summary ends on one", () => {
    expect(settingsCopy.syncResultSentence("120 scenes added, 4 failed.")).toBe(
      "120 scenes added, 4 failed.",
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

describe("a facet with nothing picked names what its menu covers", () => {
  it("reads as one phrase whatever case the source spelled the menu's name in", () => {
    expect(copy.facetCoversEverything("Tags")).toBe("All tags");
    expect(copy.facetCoversEverything("Performers")).toBe("All performers");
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

describe("the confirmation names what the choice covers and what it costs", () => {
  it("states no count at one, what the choice costs, and that it cannot be taken back", () => {
    const message = copy.allScenesConfirmation(1, "studio");

    expect(message).not.toContain("This covers");
    expect(message).toContain(copy.ALL_SCENES_ADDS_THE_BACK_CATALOGUE);
    expect(message).toContain(copy.ALL_SCENES_IS_NOT_UNDONE_BY_A_LATER_SCOPE_CHANGE);
  });

  // A performer has no narrower scope to go back to.
  it("says nothing about narrowing the scope to a performer", () => {
    const message = copy.allScenesConfirmation(1, "performer");

    expect(message).toContain(copy.ALL_SCENES_ADDS_THE_BACK_CATALOGUE);
    expect(message).not.toContain(copy.ALL_SCENES_IS_NOT_UNDONE_BY_A_LATER_SCOPE_CHANGE);
  });

  it("names the count at many", () => {
    const message = copy.allScenesConfirmation(12, "studio");

    expect(message).toContain("This covers 12 studios.");
  });

  it("names what the search covers and that it takes files in", () => {
    expect(copy.searchAllMonitoredConfirmation(1, "studio")).not.toContain("This covers");

    const message = copy.searchAllMonitoredConfirmation(40, "performer");

    expect(message).toContain("This covers 40 performers.");
    expect(message).toContain(
      "Whisparr searches for every scene it monitors for these performers and downloads",
    );

    // The search writes no flag, so the scope's consequences must not appear.
    expect(message).not.toContain(copy.ALL_SCENES_ADDS_THE_BACK_CATALOGUE);
  });

  it("states that the narrower scope adds the studios and excludes their older scenes", () => {
    const message = copy.newReleasesConfirmation(3);

    expect(message).toContain("This covers 3 studios.");
    expect(message).toContain("Whisparr adds any of these studios it does not have. Cove links");
    expect(message).toContain(copy.NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES);
  });
});
