/**
 * The four-way split every read surface renders through: reading, loaded with content, loaded and
 * empty, failed.
 */

type AsyncRegionStatus = "reading" | "content" | "empty" | "failed";

export interface AsyncRegionState {
  readonly status: AsyncRegionStatus;
  /** A read failed while content was already on screen. */
  readonly outage: boolean;
}

export interface AsyncRead {
  readonly reading: boolean;
  /** The most recent completed read failed. */
  readonly failed: boolean;
  /** Content from an earlier successful read is on screen. */
  readonly hasContent: boolean;
}

/**
 * The read a query's own flags describe: in flight while it fetches, content once it has data. A read
 * that waits for the browser to be online again got no answer, so it counts as failed.
 */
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
 * Which of the four states `read` is in.
 *
 * A read in flight over content keeps the content, and a failed read over content keeps it and
 * raises the outage flag. Blanking on a failed refresh would replace a correct answer with none.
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
