// @vitest-environment jsdom
import { expect, test } from "vitest";
import { render, screen } from "@testing-library/react";

import { WAITING_FOR_WHISPARR } from "./copy";
import { CoveLinksContext } from "./PlaceSentence";
import { RefusalNotice } from "./RefusalNotice";

test("a reason that names no page is a note with no link", () => {
  render(
    <CoveLinksContext value={true}>
      <RefusalNotice reason={WAITING_FOR_WHISPARR} />
    </CoveLinksContext>,
  );

  expect(screen.getByRole("note").textContent).toBe(WAITING_FOR_WHISPARR);
  expect(screen.queryByRole("link")).toBeNull();
});
