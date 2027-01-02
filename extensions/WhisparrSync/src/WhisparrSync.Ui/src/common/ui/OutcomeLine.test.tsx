// @vitest-environment jsdom
import { expect, test, vi } from "vitest";
import type { ReactNode } from "react";
import { render, screen } from "@testing-library/react";

import { OutcomeLine } from "./OutcomeLine";
import { CoveLinksContext } from "./PlaceSentence";

vi.mock("@cove/runtime/components", () => ({ navigateToUrl: () => true }));

function WithCoveLinks({ children }: Readonly<{ children: ReactNode }>) {
  return <CoveLinksContext value={true}>{children}</CoveLinksContext>;
}

test("the live region is there before the answer, and the answer arrives inside it", () => {
  const { rerender } = render(<OutcomeLine outcome={null} />, {
    wrapper: WithCoveLinks,
  });
  const region = screen.getByRole("status");
  expect(region.textContent).toBe("");

  rerender(
    <OutcomeLine
      outcome={{
        mark: "done",
        sentence: "The job started. Its progress is in Settings → Operations → Jobs.",
      }}
    />,
  );

  expect(screen.getByRole("status")).toBe(region);
  expect(region.getAttribute("aria-live")).toBe("polite");
  expect(
    screen.getByRole("link", { name: "Settings → Operations → Jobs" }).closest("[role='status']"),
  ).toBe(region);
});

test("a name is set apart where it stands, also where the sentence has the same word elsewhere", () => {
  const sentence = "Search name saved: Search. To use it now, select Search all monitored.";
  render(<OutcomeLine outcome={{ mark: "done", sentence, name: "Search" }} />);

  expect(screen.getByRole("status").textContent).toBe(sentence);
  const name = screen.getByText("Search");
  expect(name.className).toBe("font-medium text-foreground");
  expect(name.previousSibling?.textContent).toBe("Search name saved: ");
});

test.each([
  ["problem", "var(--color-amber-400)"],
  ["done", "var(--color-green-400)"],
] as const)("an outcome is drawn behind its own mark: %s", (mark, color) => {
  render(<OutcomeLine outcome={{ mark, sentence: "The press ended." }} />);

  const region = screen.getByRole("status");
  expect(region.textContent).toBe("The press ended.");
  expect(region.querySelector("svg")?.style.color).toBe(color);
});
