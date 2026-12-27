type AsyncRegionStatus = "reading" | "content" | "empty" | "failed";

export interface AsyncRegionState {
  readonly status: AsyncRegionStatus;
  /** A read failed while content was already on screen. */
  readonly outage: boolean;
}

export interface AsyncRead {
  readonly reading: boolean;
  readonly failed: boolean;
  /** From an earlier successful read. */
  readonly hasContent: boolean;
}

/** A read that waits for the browser to be online again got no answer, so it counts as failed. */
export function asyncReadOf(query: {
  isFetching: boolean;
  isPaused: boolean;
  isError: boolean;
  data: unknown;
}): AsyncRead {
  return {
    reading: query.isFetching,
    failed: query.isError || query.isPaused,
    hasContent: query.data !== undefined,
  };
}

/**
 * A read in flight over content keeps the content, and a failed one keeps it and raises the outage
 * flag.
 */
export function deriveAsyncRegionState(read: AsyncRead): AsyncRegionState {
  if (read.hasContent) {
    return { status: "content", outage: !read.reading && read.failed };
  }
  if (read.reading) {
    return { status: "reading", outage: false };
  }
  if (read.failed) {
    return { status: "failed", outage: false };
  }
  return { status: "empty", outage: false };
}
