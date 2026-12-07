// @vitest-environment jsdom
import { afterEach, test, expect } from "vitest";
import { cleanup, render } from "@testing-library/react";

import { WhisparrMark } from "./WhisparrMark";

afterEach(cleanup);

test("draws Whisparr's own mark", () => {
  const { container } = render(<WhisparrMark />);
  const svg = container.querySelector("svg");

  expect(svg?.getAttribute("viewBox")).toBe("0 0 1200 1200");
  expect(container.querySelector("ellipse")?.getAttribute("fill")).toBe("#241c1f");
  expect(container.querySelector("path[transform]")?.getAttribute("transform")).toContain(
    "matrix(",
  );
});

test("the mark contributes no text, so the control keeps the only name it has", () => {
  const { container } = render(<WhisparrMark />);
  const svg = container.querySelector("svg");

  expect(container.textContent).toBe("");
  expect(svg?.getAttribute("aria-hidden")).toBe("true");
  expect(svg?.getAttribute("focusable")).toBe("false");
});

test("the caller's class reaches the element, so the button decides the size", () => {
  const { container } = render(<WhisparrMark className="h-5 w-5" />);

  expect(container.querySelector("svg")?.getAttribute("class")).toBe("h-5 w-5");
});
