import { describe, expect, it } from "vitest";

import { deriveAsyncRegionState, storedRead, type AsyncRead } from "./asyncRegionLogic";

const read = (over: Partial<AsyncRead>): AsyncRead => ({
  reading: false,
  failed: false,
  hasContent: false,
  ...over,
});

describe("a surface still reading", () => {
  it("reads as reading rather than as empty when it has nothing yet", () => {
    expect(deriveAsyncRegionState(read({ reading: true }))).toEqual({
      status: "reading",
      outage: false,
    });
  });

  it("keeps content it already has rather than blanking for a refresh", () => {
    expect(deriveAsyncRegionState(read({ reading: true, hasContent: true }))).toEqual({
      status: "content",
      outage: false,
    });
  });
});

describe("a read that finished", () => {
  it("tells a genuinely empty answer apart from a failed one", () => {
    const empty = deriveAsyncRegionState(read({}));
    const failed = deriveAsyncRegionState(read({ failed: true }));
    expect(empty.status).toBe("empty");
    expect(failed.status).toBe("failed");
    expect(empty).not.toEqual(failed);
  });

  it("renders content when it has some", () => {
    expect(deriveAsyncRegionState(read({ hasContent: true }))).toEqual({
      status: "content",
      outage: false,
    });
  });
});

describe("a refresh that failed over content on screen", () => {
  it("keeps the content and raises the outage flag rather than reading as failed", () => {
    expect(deriveAsyncRegionState(read({ failed: true, hasContent: true }))).toEqual({
      status: "content",
      outage: true,
    });
  });
});

describe("the read of a stored answer", () => {
  it("is reading before the answer arrives and failed when the read failed", () => {
    expect(storedRead(null, false)).toEqual({ reading: true, failed: false, hasContent: false });
    expect(storedRead(null, true)).toEqual({ reading: false, failed: true, hasContent: false });
  });

  // A re-read that fails while the answer is on screen must reach the state machine as a failure,
  // or the outage is never raised and the stale answer stands unmarked.
  it("carries a failed re-read through when there is content to keep", () => {
    const stored = storedRead(true, true);

    expect(stored).toEqual({ reading: false, failed: true, hasContent: true });
    expect(deriveAsyncRegionState(stored)).toEqual({ status: "content", outage: true });
  });

  // The control on the assertion above. With nothing to keep, a failed re-read must not become a
  // failure state: the failure branch would replace the genuine zero with an error.
  it("does not turn a failed re-read into a failure when there is nothing to keep", () => {
    const stored = storedRead(false, true);

    expect(stored).toEqual({ reading: false, failed: false, hasContent: false });
    expect(deriveAsyncRegionState(stored)).toEqual({ status: "empty", outage: false });
  });
});
