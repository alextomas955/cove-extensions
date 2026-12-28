// @vitest-environment jsdom
import { expect, test } from "vitest";
import { render, screen } from "@testing-library/react";

import { WhisparrHeading } from "./WhisparrHeading";

test("the heading announces the name once, not once for the mark and once for the word", () => {
  render(
    <section aria-labelledby="heading">
      <h3 id="heading">
        <WhisparrHeading className="text-xs" />
      </h3>
    </section>,
  );

  expect(screen.getByRole("region", { name: "Whisparr" })).toBeDefined();
});
