// Each expectation is written out, not derived from the module: a count computed the same way
// twice agrees with itself whatever it is counting.
import { expect, test } from "vitest";

import { pageFigures, tallyReadings } from "./libraryTallyLogic";

test("the states partition the cards with a reading, one of unknown status included", () => {
  const tally = tallyReadings([
    { state: "monitored", inLibrary: false },
    { state: "unmonitored", inLibrary: false },
    { state: "notAdded", inLibrary: false },
    { state: "excluded", inLibrary: false },
    { state: "statusUnknown", inLibrary: null },
  ]);

  expect(tally.states).toEqual({
    monitored: 1,
    unmonitored: 1,
    notAdded: 1,
    excluded: 1,
    statusUnknown: 1,
  });
  expect(tally.counted).toBe(5);
});

test("a card nothing can be said for is counted nowhere at all", () => {
  const tally = tallyReadings([null, null, { state: "monitored", inLibrary: false }]);

  expect(tally.counted).toBe(1);
  expect(tally.states.statusUnknown).toBe(0);
});

test("a file nothing established is not counted as one the instance does not hold", () => {
  const tally = tallyReadings([{ state: "monitored", inLibrary: null }]);

  expect(tally.inLibrary).toBe(0);
  expect(tally.counted).toBe(1);
});

test("nothing on the page is every count at zero", () => {
  const tally = tallyReadings([]);

  expect(tally.counted).toBe(0);
  expect(tally.inLibrary).toBe(0);
  expect(Object.values(tally.states)).toEqual([0, 0, 0, 0, 0]);
});

// Cove's own rule for a long list. The page size alone does not decide it, because Cove draws a
// short list whole however large the page.
test.each([
  [40, 500, "On this page"],
  [250, 100, "On this page"],
  [250, 101, "On screen"],
  [0, 12, "On screen"],
])(
  "the figures of a page of %i over %i cards are of the cards: %s",
  (perPage, totalCount, scope) => {
    const figures = pageFigures({
      kind: "video",
      tally: tallyReadings([{ state: "monitored", inLibrary: false }]),
      page: { totalCount, filter: { perPage }, registered: 1, answered: 1 },
      statesAReason: false,
    });

    expect(figures.scope).toBe(scope);
  },
);
