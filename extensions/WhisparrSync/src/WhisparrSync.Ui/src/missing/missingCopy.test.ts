import { expect, test } from "vitest";

import * as copy from "./missingCopy";

const STUDIO = "this studio";

test("a list short of the source's states both figures, also where Whisparr has no scene yet", () => {
  expect(copy.catalogueShortfall({ listed: 12, counted: 1340 }, STUDIO)).toBe(
    "Whisparr has 12 of about 1,340 scenes for this studio.",
  );
  expect(copy.catalogueShortfall({ listed: 0, counted: 1340 }, STUDIO)).toBe(
    "Whisparr has 0 of about 1,340 scenes for this studio.",
  );
});

test("the progress of an add states the one figure there is where the source gave no count", () =>
  expect(copy.catalogueAddProgress(1, null, STUDIO)).toBe(
    "Whisparr has 1 scene for this studio so far. This can take several minutes. The list updates by itself.",
  ));

test.each([
  [
    { count: 40, total: 153 },
    "40 of your 153 videos have no StashDB ID, so some of them may show here as missing. To add the IDs, show these videos, select them, then select Research.",
  ],
  [
    { count: 1, total: 153 },
    "1 of your 153 videos has no StashDB ID, so it may show here as missing. To add the ID, show this video, select it, then select Research.",
  ],
  [
    { count: 1, total: 1 },
    "Your video has no StashDB ID, so it may show here as missing. To add the ID, show this video, select it, then select Research.",
  ],
  [
    { count: 5, total: 5 },
    "None of your 5 videos has a StashDB ID, so some of them may show here as missing. To add the IDs, show these videos, select them, then select Research.",
  ],
])(
  "the sentence for videos that cannot be matched agrees with their number: %o",
  (videos, sentence) => expect(copy.unmatchedVideosLine(videos, "StashDB")).toBe(sentence),
);

test.each([
  [
    { count: 1, total: 1 },
    "This can download scenes you already have, because your video has no StashDB ID.",
  ],
  [
    { count: 5, total: 5 },
    "This can download scenes you already have, because none of your 5 videos has a StashDB ID.",
  ],
  [
    { count: 40, total: 153 },
    "This can download scenes you already have, because 40 of your 153 videos have no StashDB ID.",
  ],
])(
  "the warning before a download names the videos that cannot be matched: %o",
  (videos, sentence) => expect(copy.canDownloadOwnedScenes(12, videos, "StashDB")).toBe(sentence),
);

test.each([
  [
    3,
    "Whisparr stops monitoring these scenes and does not add them again, even for a monitored studio or performer. No file is deleted.\n\nThey leave this list. To bring them back, select Filters → Status → Excluded, then Remove exclusion. They come back unmonitored, unless a monitored studio or performer adds them.",
  ],
  [
    1,
    "Whisparr stops monitoring this scene and does not add it again, even for a monitored studio or performer. No file is deleted.\n\nIt leaves this list. To bring it back, select Filters → Status → Excluded, then Remove exclusion. It comes back unmonitored, unless a monitored studio or performer adds it.",
  ],
])("the confirmation of Exclude says where %i scenes go", (count, sentence) =>
  expect(copy.missingExcludeConfirmation(count)).toBe(sentence),
);

test("the confirmation of Monitor all says that more than one scene can be on other pages", () => {
  expect(copy.monitorAllConfirmation(1665)).toBe(
    "This covers every page of the list. Whisparr downloads each scene when your indexers have it.",
  );
  expect(copy.monitorAllConfirmation(1)).toBe("Whisparr downloads it when your indexers have it.");
});

test("the confirmation of Unmonitor all says the same of its pages", () => {
  expect(copy.unmonitorAllConfirmation(1665)).toBe(
    "This covers every page of the list. Nothing is deleted.",
  );
  expect(copy.unmonitorAllConfirmation(1)).toBe("Nothing is deleted.");
});

test("the confirmations for one selected scene say that it is one", () => {
  expect(copy.missingSearchConfirmation(1)).toBe(
    "If this scene is in Whisparr, Whisparr searches for it and downloads what it finds.",
  );
  expect(copy.sceneMonitorConfirmation(1)).toBe(
    "Whisparr downloads it when your indexers have it.",
  );
});
