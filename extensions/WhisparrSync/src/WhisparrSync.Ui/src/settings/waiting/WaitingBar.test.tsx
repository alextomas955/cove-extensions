// @vitest-environment jsdom
import { expect, test } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { errorAnswer, neverAnswers, onRoute } from "../../common/lib/testHost";
import type { WaitingCount } from "../../wire";
import { WaitingBar } from "./WaitingBar";

const NOT_READ = "Cove could not read what is waiting for you";

const waiting = (
  downloads: number | null,
  files: number,
  hasUnlistedFiles = false,
): WaitingCount => ({ downloads, files, hasUnlistedFiles });

test.each<[WaitingCount, string]>([
  [waiting(3, 6), "3 downloads need a decision, 6 files not imported"],
  [waiting(1, 0), "1 download needs a decision"],
  [waiting(0, 1), "1 file not imported"],
  [waiting(3, 3, true), "3 downloads need a decision, at least 4 files not imported"],
  [waiting(0, 0, true), "At least 1 file not imported"],
  [waiting(null, 3), "3 files not imported. Cove could not read the downloads."],
])("says what waits: %j", async (count, parts) => {
  onRoute("GET", "waiting/count", count);
  render(withQueryClient(<WaitingBar isConnected />));

  const bar = await screen.findByRole("region", { name: "Waiting for you" });
  expect(bar.querySelector("p")?.textContent).toBe(parts);
});

test("a count that could not be read says so, and can be read again", async () => {
  onRoute("GET", "waiting/count", errorAnswer(500));
  render(withQueryClient(<WaitingBar isConnected />));
  expect(await screen.findByRole("region", { name: NOT_READ })).toBeDefined();

  onRoute("GET", "waiting/count", waiting(1, 0));
  await userEvent.setup().click(screen.getByRole("button", { name: "Try again" }));

  expect(await screen.findByRole("region", { name: "Waiting for you" })).toBeDefined();
  expect(screen.queryByRole("region", { name: NOT_READ })).toBeNull();
});

test("Try again keeps its place and the focus while the count is read again", async () => {
  onRoute("GET", "waiting/count", errorAnswer(500));
  render(withQueryClient(<WaitingBar isConnected />));
  const button = await screen.findByRole("button", { name: "Try again" });

  onRoute("GET", "waiting/count", neverAnswers);
  await userEvent.setup().click(button);

  expect(document.activeElement).toBe(button);
  expect(button.getAttribute("aria-label")).toBe("Try again. Waiting for Whisparr.");
});

test.each([waiting(1, 0), waiting(0, 0)])(
  "the focus stays at the place of the notice after the answer %j",
  async (count) => {
    onRoute("GET", "waiting/count", errorAnswer(500));
    render(withQueryClient(<WaitingBar isConnected />));
    const button = await screen.findByRole("button", { name: "Try again" });

    onRoute("GET", "waiting/count", count);
    await userEvent.setup().click(button);

    await waitFor(() => {
      expect(screen.queryByRole("region", { name: NOT_READ })).toBeNull();
    });
    expect(document.activeElement).not.toBe(document.body);
  },
);
