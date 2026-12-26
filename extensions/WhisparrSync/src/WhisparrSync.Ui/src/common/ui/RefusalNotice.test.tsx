// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";

import { setupIncompleteReason, WAITING_FOR_WHISPARR } from "./copy";
import { RefusalNotice } from "./RefusalNotice";

afterEach(cleanup);

test("a reason that names no page is a note with no link", () => {
  render(<RefusalNotice reason={WAITING_FOR_WHISPARR} coveLinks />);

  expect(screen.getByRole("note").textContent).toBe(WAITING_FOR_WHISPARR);
  expect(screen.queryByRole("link")).toBeNull();
});

test.each([
  [true, 1],
  [false, 0],
])(
  "draws the settings path as a link only for an account that can open settings (%s)",
  (coveLinks, links) => {
    render(
      <RefusalNotice reason={setupIncompleteReason("connection", null)} coveLinks={coveLinks} />,
    );

    expect(
      screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
    ).toHaveLength(links);
    expect(screen.getByRole("note").textContent).toBe(
      "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
    );
  },
);
