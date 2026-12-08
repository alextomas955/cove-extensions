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

/** The read a query's own flags describe: in flight while it fetches, content once it has data. */
export function asyncReadOf(query: {
  isFetching: boolean;
  isError: boolean;
  data: unknown;
}): AsyncRead {
  return { reading: query.isFetching, failed: query.isError, hasContent: query.data !== undefined };
}

/**
 * The read of a stored answer, where `hasContent` is null until the answer has arrived.
 *
 * A failure is carried only where there is content to keep beside it. With none, the failure
 * branch would replace an answer that is the genuine zero with an error.
 */
export function storedRead(hasContent: boolean | null, failed: boolean): AsyncRead {
  if (hasContent === null) {
    return { reading: !failed, failed, hasContent: false };
  }
  return { reading: false, failed: hasContent && failed, hasContent };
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
