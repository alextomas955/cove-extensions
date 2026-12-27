import { cleanup } from "@testing-library/react";
import { afterEach, vi } from "vitest";

import { resetHost } from "./common/lib/testHost";
// As the bundle entry does, so that a refusal reaches the code under test as an `ApiError`.
import "./common/lib/wireErrors";

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  resetHost();
});
