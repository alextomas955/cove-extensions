import { describe, expect, it } from "vitest";

import * as copy from "./copy";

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

describe("the selection count reads at zero, one and many", () => {
  it("names the number and nothing that has to agree with it", () => {
    // No noun after the number, matching the host selection bar's wording, so there is no plural
    // form to disagree with the count.
    expect(copy.selectionCount(0)).toBe("0 selected");
    expect(copy.selectionCount(1)).toBe("1 selected");
    expect(copy.selectionCount(2)).toBe("2 selected");
  });
});
