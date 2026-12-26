// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";

import { OutcomeLine } from "./OutcomeLine";

vi.mock("@cove/runtime/components", () => ({ navigateToUrl: () => true }));

afterEach(cleanup);

test("the live region is there before the answer, and the answer arrives inside it", () => {
  const { rerender } = render(<OutcomeLine kind="success" sentence={null} coveLinks />);
  const region = screen.getByRole("status");
  expect(region.textContent).toBe("");

  rerender(
    <OutcomeLine
      kind="success"
      sentence="The job started. Its progress is in Settings → Operations → Jobs."
      coveLinks
    />,
  );

  expect(screen.getByRole("status")).toBe(region);
  expect(region.getAttribute("aria-live")).toBe("polite");
  expect(
    screen.getByRole("link", { name: "Settings → Operations → Jobs" }).closest("[role='status']"),
  ).toBe(region);
});
