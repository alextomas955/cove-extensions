import { describe, expect, it } from "vitest";

import * as settingsCopy from "./settingsCopy";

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
