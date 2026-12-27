import { describe, expect, it } from "vitest";

import * as settingsCopy from "./settingsCopy";

it("says what a local address means where Whisparr did not answer at it", () => {
  expect(settingsCopy.connectionFailure("unreachable", "http://localhost:6969")).toBe(
    "Cove could not reach Whisparr at http://localhost:6969. That address is the computer or container Cove runs in. If Whisparr runs in another one, enter its container name or IP address.",
  );
});

describe("the last sync line carries the job's own summary", () => {
  it("ends on one period whether or not the summary ends on one", () => {
    expect(settingsCopy.syncResultSentence("120 scenes added, 4 refused by Whisparr.")).toBe(
      "120 scenes added, 4 refused by Whisparr.",
    );
    expect(settingsCopy.syncResultSentence("120 scenes added")).toBe("120 scenes added.");
  });
});
