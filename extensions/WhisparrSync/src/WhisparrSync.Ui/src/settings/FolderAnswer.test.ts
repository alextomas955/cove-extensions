// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, screen, waitFor } from "@testing-library/react";

import { resetHost } from "../common/lib/testHost";
import { FOLDER_SAVE_STORED } from "./settingsCopy";
import {
  press,
  typeInto,
  mount,
  answerSaves,
  settledLineFor,
  lineFor,
  viewOf,
  answerReads,
  lineWithNoVideoFor,
  puts,
} from "./testFolderList";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(resetHost);

afterEach(cleanup);

test("Remove this path under the open field takes the set path off and closes the field", async () => {
  answerReads(
    viewOf(settledLineFor("/media", "/data/media")),
    viewOf({ ...settledLineFor("/media", "/found/media"), mapping: null }),
  );
  answerSaves({ "/media": { outcome: "removed", refusal: null, tried: [] } });

  const page = await mount();
  await press(page.user, page.changeFor("/media"));
  await press(page.user, page.removeFor("/media"));

  const answer = await screen.findByText("Path removed.");
  await waitFor(() => {
    expect(page.inputFor("/media")).toBeNull();
  });
  expect(screen.getByText("/found/media")).toBeDefined();
  expect(puts()[0].body).toEqual({ coveRoot: "/media", instancePath: "" });
  // The pressed control went away with the field.
  expect(document.activeElement).not.toBe(document.body);
  expect(document.activeElement?.contains(answer)).toBe(true);
});

test.each([
  {
    row: "a set path that does not work",
    before: lineFor("/media", ["/movies"], "/movies"),
    after: lineFor("/media"),
  },
  {
    row: "a set path with no scanned video to check",
    before: lineWithNoVideoFor("/media", "/movies"),
    after: lineWithNoVideoFor("/media", null),
  },
  {
    row: "a set path that works, on a folder that needs one",
    before: settledLineFor("/media", "/movies"),
    after: lineFor("/media"),
  },
])("removing $row keeps the keyboard focus on the answer", async ({ before, after }) => {
  answerReads(viewOf(before), viewOf(after));
  answerSaves({ "/media": { outcome: "removed", refusal: null, tried: [] } });

  const page = await mount();
  const change = page.changeFor("/media");
  if (change !== null) await press(page.user, change);
  await press(page.user, page.removeFor("/media"));
  await waitFor(() => {
    expect(page.removeFor("/media")).toBeNull();
  });

  // The page body contains every answer, so it is ruled out first.
  expect(document.activeElement).not.toBe(document.body);
  expect(document.activeElement?.contains(screen.getByText("Path removed."))).toBe(true);
});

test("a save that did not resolve leaves the prompt standing and says what was tried, as an error", async () => {
  answerReads(viewOf(lineFor("/media")));
  answerSaves({
    "/media": { outcome: "refused", refusal: "nothingResolved", tried: ["/wrong/media"] },
  });

  const page = await mount();
  await typeInto(page, "/media", "/wrong");
  await press(page.user, page.saveFor("/media"));

  const answer = await screen.findByText(
    "Whisparr does not have this folder's files at /wrong. Check the path and save again.",
  );
  expect(answer.style.color).toBe("var(--color-red-400)");
  expect(page.prompts().length).toBe(1);
});

test("each folder keeps the answer to its own last save", async () => {
  answerReads(viewOf(lineFor("/media"), lineFor("/archive")));
  answerSaves({
    "/media": { outcome: "refused", refusal: "nothingResolved", tried: ["/first/media"] },
    "/archive": { outcome: "refused", refusal: "nothingResolved", tried: ["/second/archive"] },
  });

  const page = await mount();
  await typeInto(page, "/media", "/first");
  await press(page.user, page.saveFor("/media"));
  await screen.findByText(/files at \/first\./);
  await typeInto(page, "/archive", "/second");
  await press(page.user, page.saveFor("/archive"));

  await screen.findByText(/files at \/second\./);
  expect(page.promptFor("/media")?.textContent).toContain("files at /first.");
  expect(page.promptFor("/archive")?.textContent).toContain("files at /second.");
});

test("a stored path reads as a success, and Change then opens the field holding it", async () => {
  answerReads(viewOf(lineFor("/media")), viewOf(settledLineFor("/media", "/data/media")));
  answerSaves({ "/media": { outcome: "stored", refusal: null, tried: ["/data/media"] } });

  const page = await mount();
  await typeInto(page, "/media", "/data/media");
  await press(page.user, page.saveFor("/media"));

  const answer = await screen.findByText(FOLDER_SAVE_STORED);
  expect(answer.style.color).toBe("var(--color-green-400)");
  await waitFor(() => {
    expect(page.changeFor("/media")).not.toBeNull();
  });
  expect(screen.getByText(FOLDER_SAVE_STORED)).toBeDefined();

  await press(page.user, page.changeFor("/media"));

  expect(page.inputFor("/media")?.value).toBe("/data/media");
});

test("the answer to a saved path goes once another path is typed", async () => {
  answerReads(viewOf(lineFor("/media")), viewOf(settledLineFor("/media", "/data/media")));
  answerSaves({ "/media": { outcome: "stored", refusal: null, tried: ["/data/media"] } });

  const page = await mount();
  await typeInto(page, "/media", "/data/media");
  await press(page.user, page.saveFor("/media"));
  await waitFor(() => {
    expect(page.changeFor("/media")).not.toBeNull();
  });
  await press(page.user, page.changeFor("/media"));
  expect(screen.getByText(FOLDER_SAVE_STORED)).toBeDefined();

  await typeInto(page, "/media", "/new");

  expect(screen.queryByText(FOLDER_SAVE_STORED)).toBeNull();
});
