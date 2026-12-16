// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";

import { Toggle } from "./fields";

afterEach(cleanup);

test("a switch's helper text is its accessible description", () => {
  render(
    <Toggle
      label="Rename on import"
      helper="Applies to files Cove imports from now on."
      checked={false}
      onChange={() => undefined}
    />,
  );

  const toggle = screen.getByRole("switch", { name: "Rename on import" });
  expect(
    screen.queryByRole("switch", { description: "Applies to files Cove imports from now on." }),
  ).toBe(toggle);
});
