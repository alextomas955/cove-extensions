// @vitest-environment jsdom
import { expect, test } from "vitest";
import { act, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, onRoute } from "../common/lib/testHost";
import type { PreviewItemView } from "../wire";
import { renameSelected } from "./renameSelected";

const ITEM: PreviewItemView = {
  fileId: 1,
  oldFullPath: "/lib/raw.mkv",
  newFullPath: "/lib/Film.mkv",
  status: "rename",
  newBasename: "Film.mkv",
  reason: null,
  suffixed: false,
  sanitized: false,
  inFlightPathOverflow: false,
};

async function press() {
  onRoute("POST", "preview", {
    items: [ITEM],
    summary: { volumePairs: [], confirmLevel: "light", inFlightPathOverflowCount: 0 },
  });
  onRoute("POST", "renamer", { jobId: "job-1" });
  let result: ReturnType<typeof renameSelected> | undefined;
  await act(async () => {
    result = renameSelected(undefined, { entityType: "video", entityIds: [7, 8] });
    await Promise.resolve();
  });
  await screen.findByRole("dialog", { name: "Rename 1 selected item?" });
  return { user: userEvent.setup(), result };
}

const renameRequests = () => callsTo("POST", "renamer");

test("the question opens with the focus on Cancel, so Enter renames nothing", async () => {
  const { user, result } = await press();

  expect(document.activeElement).toBe(screen.getByRole("button", { name: "Cancel" }));
  await user.keyboard("{Enter}");

  expect(await result).toEqual({ cancelled: true });
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(renameRequests()).toEqual([]);
});

test("Escape closes the question and renames nothing", async () => {
  const { user, result } = await press();

  await user.keyboard("{Escape}");

  expect(await result).toEqual({ cancelled: true });
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(renameRequests()).toEqual([]);
});

test("two quick presses on Rename start one rename of the selection", async () => {
  const { user, result } = await press();

  await user.dblClick(screen.getByRole("button", { name: "Rename" }));

  expect(await result).toEqual({});
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(renameRequests().map((call) => call.body)).toEqual([
    { entityType: "video", entityIds: [7, 8] },
  ]);
});
