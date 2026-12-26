// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render } from "@testing-library/react";

import { WhisparrLogo } from "./WhisparrLogo";

afterEach(cleanup);

test("each instance masks through an id of its own", () => {
  const { container } = render(
    <>
      <WhisparrLogo className="h-4 w-4" />
      <WhisparrLogo className="h-4 w-4" />
    </>,
  );

  const ids = [...container.querySelectorAll("mask")].map((mask) => mask.id);

  expect(ids, "two marks did not draw two masks").toHaveLength(2);
  expect(ids[0], "two marks share one mask id, so the second overwrites the first").not.toBe(
    ids[1],
  );
});
