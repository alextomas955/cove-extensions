import { expect, test } from "vitest";

import * as copy from "./missingCopy";

const STUDIO = "this studio";

test("a list short of the source's says none rather than 0 where Whisparr has no scene yet", () => {
  expect(copy.catalogueShortfall({ listed: 12, counted: 1340 }, STUDIO)).toBe(
    "Whisparr has 12 of about 1,340 scenes for this studio.",
  );
  expect(copy.catalogueShortfall({ listed: 0, counted: 1340 }, STUDIO)).toBe(
    "Whisparr has none of the about 1,340 scenes for this studio.",
  );
});

test("the progress of an add states the one figure there is where the source gave no count", () =>
  expect(copy.catalogueAddProgress(1, null, STUDIO)).toBe(
    "Whisparr has 1 scene for this studio so far. This can take several minutes. The list updates by itself.",
  ));

test.each([
  [
    { count: 40, total: 153 },
    "40 of your 153 videos have no StashDB ID. Cove cannot match them, so some of them can show here as missing. To add the IDs, show these videos, select them, then select Research.",
  ],
  [
    { count: 1, total: 153 },
    "1 of your 153 videos has no StashDB ID. Cove cannot match it, so it can show here as missing. To add the ID, show this video, select it, then select Research.",
  ],
  [
    { count: 1, total: 1 },
    "Your video has no StashDB ID. Cove cannot match it, so it can show here as missing. To add the ID, show this video, select it, then select Research.",
  ],
  [
    { count: 5, total: 5 },
    "None of your 5 videos has a StashDB ID. Cove cannot match them, so some of them can show here as missing. To add the IDs, show these videos, select them, then select Research.",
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
    "This covers 3 scenes. Whisparr stops monitoring these scenes and does not add them again, even for a monitored studio or performer. No file is deleted. Remove exclusion does not monitor them again. If Whisparr does not have them, a monitored studio or performer can then add them again, monitored.\n\nThey leave this list. To see them, select Filters → Status → Excluded.",
  ],
  [
    1,
    "This covers 1 scene. Whisparr stops monitoring this scene and does not add it again, even for a monitored studio or performer. No file is deleted. Remove exclusion does not monitor it again. If Whisparr does not have it, a monitored studio or performer can then add it again, monitored.\n\nIt leaves this list. To see it, select Filters → Status → Excluded.",
  ],
])("the confirmation of Exclude says where %i scenes go", (count, sentence) =>
  expect(copy.missingExcludeConfirmation(count)).toBe(sentence),
);

test("the confirmation of Monitor all names how many scenes the list holds, and that each downloads", () => {
  expect(copy.monitorAllConfirmation(1665)).toBe(
    "Whisparr monitors all 1,665 scenes in this list, across every page, and downloads each one when your indexers offer it.",
  );
  expect(copy.monitorAllConfirmation(1)).toBe(
    "Whisparr monitors the 1 scene in this list and downloads it when your indexers offer it.",
  );
});
