import { expect, it } from "vitest";

import { syncResultSentence } from "./syncCopy";

it("ends the last sync line on one period whether or not the job's summary ends on one", () => {
  expect(syncResultSentence("120 scenes added, 4 refused by Whisparr.")).toBe(
    "120 scenes added, 4 refused by Whisparr.",
  );
  expect(syncResultSentence("120 scenes added")).toBe("120 scenes added.");
});
