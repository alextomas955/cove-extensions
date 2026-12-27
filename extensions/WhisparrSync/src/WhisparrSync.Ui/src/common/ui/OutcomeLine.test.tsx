// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import type { ReactNode } from "react";
import { cleanup, render, screen } from "@testing-library/react";

import { MarkedOutcomeLine, OutcomeLine } from "./OutcomeLine";
import { CoveLinksContext } from "./PlaceSentence";

vi.mock("@cove/runtime/components", () => ({ navigateToUrl: () => true }));

afterEach(cleanup);

function WithCoveLinks({ children }: Readonly<{ children: ReactNode }>) {
  return <CoveLinksContext value={true}>{children}</CoveLinksContext>;
}

test("the live region is there before the answer, and the answer arrives inside it", () => {
  const { rerender } = render(<OutcomeLine kind="success" sentence={null} />, {
    wrapper: WithCoveLinks,
  });
  const region = screen.getByRole("status");
  expect(region.textContent).toBe("");

  rerender(
    <OutcomeLine
      kind="success"
      sentence="The job started. Its progress is in Settings → Operations → Jobs."
    />,
  );

  expect(screen.getByRole("status")).toBe(region);
  expect(region.getAttribute("aria-live")).toBe("polite");
  expect(
    screen.getByRole("link", { name: "Settings → Operations → Jobs" }).closest("[role='status']"),
  ).toBe(region);
});

test.each([
  ["problem", "var(--color-amber-400)"],
  ["done", "var(--color-green-400)"],
] as const)("an outcome is drawn behind its own mark: %s", (mark, color) => {
  render(<MarkedOutcomeLine outcome={{ mark, sentence: "The press ended." }} />);

  const region = screen.getByRole("status");
  expect(region.textContent).toBe("The press ended.");
  expect(region.querySelector("svg")?.style.color).toBe(color);
});
