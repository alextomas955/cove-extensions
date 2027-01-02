import { describe, expect, it } from "vitest";

import * as sceneCopy from "./sceneCopy";

describe("a video selection's titles agree with its count", () =>
  it("names one scene and many", () => {
    expect(sceneCopy.sceneBatchTitle("sync", 6)).toBe("Sync 6 scenes");
    expect(sceneCopy.sceneBatchTitle("exclude", 1)).toBe("Exclude 1 scene");
    expect(sceneCopy.sceneBatchTitle("exclude", 1200)).toBe("Exclude 1,200 scenes");
    expect(sceneCopy.sceneBatchTitle("removeExclusion", 2)).toBe("Remove exclusion of 2 scenes");
  }));
