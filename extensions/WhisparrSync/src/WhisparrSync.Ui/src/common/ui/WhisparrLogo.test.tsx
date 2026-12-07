// @vitest-environment jsdom
// The mark has no role of its own, so the svg and its masks are read off the container.
import { afterEach, expect, test } from "vitest";
import { cleanup, render } from "@testing-library/react";

import { WhisparrLogo } from "./WhisparrLogo";

afterEach(cleanup);

test("the mark takes its colour from whatever draws it", () => {
  const { container } = render(<WhisparrLogo />);

  const svg = container.querySelector("svg");
  expect(svg, "the mark drew no svg at all").not.toBeNull();
  expect(
    svg?.getAttribute("fill"),
    "the mark names a colour of its own, so it cannot carry a control's state",
  ).toBe("currentColor");
});

test("each instance masks through an id of its own", () => {
  const { container } = render(
    <>
      <WhisparrLogo />
      <WhisparrLogo />
    </>,
  );

  const ids = [...container.querySelectorAll("mask")].map((mask) => mask.id);

  expect(ids, "two marks did not draw two masks").toHaveLength(2);
  expect(ids[0], "two marks share one mask id, so the second overwrites the first").not.toBe(
    ids[1],
  );
});

test("the caller's class reaches the element, so the control decides the size", () => {
  const { container } = render(<WhisparrLogo className="h-4 w-4" />);

  expect(container.querySelector("svg")?.getAttribute("class")).toBe("h-4 w-4");
});
