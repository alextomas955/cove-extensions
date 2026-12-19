// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";

import { WhisparrHeading } from "./WhisparrHeading";

afterEach(cleanup);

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
