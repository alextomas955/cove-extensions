import { cleanup } from "@testing-library/react";
import { afterEach, vi } from "vitest";

// Loaded before any module under test: testHost and the shared request module import each other,
// and only this order gives wireErrors the class that it extends.
import { resetHost } from "./common/lib/testHost";

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  resetHost();
});
