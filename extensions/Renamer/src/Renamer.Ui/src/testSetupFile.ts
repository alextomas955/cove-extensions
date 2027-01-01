import { cleanup } from "@testing-library/react";
import { afterEach, vi } from "vitest";

import { resetHost } from "./common/lib/testHost";
// As the bundle entry does, so that a refusal reaches the code under test as an `ApiError`.
import "./common/lib/wireErrors";

// jsdom has no media queries, so a component test always gets the wide layout.
if (typeof window !== "undefined") {
  window.matchMedia = (media) =>
    Object.assign(new EventTarget(), { matches: false, media }) as MediaQueryList;
}

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  resetHost();
});
