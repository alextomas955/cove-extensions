import { cleanup } from "@testing-library/react";
import { afterEach, vi } from "vitest";

import { resetHost } from "./common/lib/testHost";
// Registers the interceptor, as the bundle entry does, so a refusal reaches the code under test as
// the error it meets in production.
import "./common/lib/wireErrors";

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  resetHost();
});
