// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { setupIncompleteReason, WAITING_FOR_WHISPARR } from "./copy";
import { RefusalNotice } from "./RefusalNotice";

const navigateToUrl = vi.hoisted(() => vi.fn((_url: string) => true));
vi.mock("@cove/runtime/components", () => ({ navigateToUrl }));

beforeEach(() => {
  navigateToUrl.mockClear();
});
afterEach(cleanup);

test("a reason that names no page is a note with no link", () => {
  render(<RefusalNotice reason={WAITING_FOR_WHISPARR} coveLinks />);

  expect(screen.getByRole("note").textContent).toBe(WAITING_FOR_WHISPARR);
  expect(screen.queryByRole("link")).toBeNull();
});

test("draws the settings path inside the sentence as a link to the settings page", async () => {
  const user = userEvent.setup();
  render(<RefusalNotice reason={setupIncompleteReason("connection")} coveLinks />);

  const link = screen.getByRole("link", { name: "Settings → Extensions → Whisparr Sync" });
  expect(link.getAttribute("href")).toBe("/settings/whisparr-sync");
  expect(screen.getByRole("note").textContent).toBe(
    "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
  );

  await user.click(link);

  expect(navigateToUrl.mock.calls).toEqual([["/settings/whisparr-sync"]]);
});

test("a modified press on the settings link leaves it to the browser", async () => {
  const user = userEvent.setup();
  render(<RefusalNotice reason={setupIncompleteReason("connection")} coveLinks />);

  await user.keyboard("{Control>}");
  await user.click(screen.getByRole("link", { name: "Settings → Extensions → Whisparr Sync" }));
  await user.keyboard("{/Control}");

  expect(navigateToUrl).not.toHaveBeenCalled();
});
