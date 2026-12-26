// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, screen, waitFor } from "@testing-library/react";

import { callsTo, resetHost } from "../common/lib/testHost";
import type { FolderMappingSaveResult } from "../wire";
import { FOLDER_AGREEMENT_WITHDRAW } from "./settingsCopy";
import {
  press,
  typeInto,
  mount,
  answerSaves,
  lineFor,
  viewOf,
  answerReads,
  MAPPINGS,
  settledLineFor,
  puts,
  lineWithNoVideoFor,
} from "./testFolderList";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(resetHost);

afterEach(cleanup);

test("a cleared field cannot be saved, so it does not remove the path", async () => {
  answerReads(viewOf(settledLineFor("/media", "/data/media")));

  const page = await mount();
  await press(page.user, page.changeFor("/media"));
  const input = page.inputFor("/media");
  if (input === null) throw new Error("No path field found under /media");
  await page.user.clear(input);
  await press(page.user, page.saveFor("/media"));

  expect(page.saveFor("/media")?.title).toBe("Save /media. Enter a path first.");
  expect(page.removeFor("/media")).toBeNull();
  expect(puts()).toEqual([]);
});

test("a set path Whisparr does not have can be saved again unedited", async () => {
  answerReads(viewOf(lineFor("/films", ["/movies"], "/movies")));
  answerSaves({ "/films": { outcome: "refused", refusal: "nothingResolved", tried: ["/movies"] } });

  const page = await mount();
  expect(page.inputFor("/films")?.value).toBe("/movies");
  expect(screen.queryByRole("button", { name: /Paths Cove tried/ })).toBeNull();

  await press(page.user, page.saveFor("/films"));
  await waitFor(() => {
    expect(puts()[0]?.body).toEqual({ coveRoot: "/films", instancePath: "/movies" });
  });
});

test("a field with no path in force shows what a path looks like and offers no removal", async () => {
  answerReads(viewOf(lineFor("/media")));

  const page = await mount();

  expect(page.inputFor("/media")?.placeholder).toBe("For example /videos");
  expect(page.removeFor("/media")).toBeNull();
});

test("each row's controls name the folder they act on", async () => {
  answerReads(viewOf(lineFor("/media"), lineFor("/archive")));

  await mount();

  expect(screen.getByRole("button", { name: "Save /media. Enter a path first." })).toBeDefined();
  expect(screen.getByRole("button", { name: "Save /archive. Enter a path first." })).toBeDefined();
});

test("a folder nothing resolved for and one whose path works show a field each", async () => {
  answerReads(viewOf(lineFor("/archive"), settledLineFor("/media", "/data/media")));
  const save = Promise.withResolvers<FolderMappingSaveResult>();
  answerSaves({ "/archive": save.promise });

  const page = await mount();
  await press(page.user, page.changeFor("/media"));
  expect(page.inputFor("/archive")).not.toBeNull();
  expect(page.inputFor("/media")).not.toBeNull();

  await typeInto(page, "/media", "/new");
  await typeInto(page, "/archive", "/data/archive");
  await press(page.user, page.saveFor("/archive"));

  expect(page.saveFor("/media")?.getAttribute("aria-disabled")).toBe("true");

  save.resolve({ outcome: "refused", refusal: "nothingResolved", tried: ["/data/archive"] });

  await waitFor(() => {
    expect(page.saveFor("/media")?.getAttribute("aria-disabled")).toBeNull();
  });
});

test("pressing that withdrawal sends no path, whatever is left typed under the folder", async () => {
  const withdrawable = lineWithNoVideoFor("/media", "/data/media");
  // The draft survives the re-read that turns /media into a line with no field. So the press below
  // meets a draft nothing on screen can reach.
  answerReads(viewOf(lineFor("/media"), lineFor("/archive")), viewOf(withdrawable));
  answerSaves({ "/archive": { outcome: "stored", refusal: null, tried: ["/data/archive"] } });

  const page = await mount();
  await typeInto(page, "/media", "/typed/earlier");
  await typeInto(page, "/archive", "/data/archive");
  await press(page.user, page.saveFor("/archive"));

  await waitFor(() => {
    expect(page.buttonNamesFor("/media")).toEqual([`${FOLDER_AGREEMENT_WITHDRAW} /media`]);
  });

  answerSaves({ "/media": { outcome: "removed", refusal: null, tried: [] } });
  await press(page.user, page.removeFor("/media"));

  await waitFor(() => {
    expect(puts()[1]?.body).toEqual({ coveRoot: "/media", instancePath: "" });
  });
});

test("saving sends the folder it is under and the path that was typed, and nothing else", async () => {
  answerReads(viewOf(lineFor("/media"), lineFor("/archive")));
  answerSaves({
    "/media": { outcome: "refused", refusal: "nothingResolved", tried: ["/data/media"] },
  });

  const page = await mount();
  await typeInto(page, "/media", "/data/media");
  await press(page.user, page.saveFor("/media"));

  await waitFor(() => {
    expect(page.client.isMutating()).toBe(0);
  });
  expect(puts()).toHaveLength(1);
  expect(puts()[0].route).toBe(MAPPINGS);
  expect(puts()[0].body).toEqual({
    coveRoot: "/media",
    instancePath: "/data/media",
  });
});

test("a saved path stays in its field when the folders could not be read again", async () => {
  answerReads(viewOf(settledLineFor("/media", "/data/media")), new Error("nothing answered"));
  answerSaves({ "/media": { outcome: "stored", refusal: null, tried: ["/new"] } });

  const page = await mount();
  await press(page.user, page.changeFor("/media"));
  const input = page.inputFor("/media");
  if (input === null) throw new Error("No path field found under /media");
  await page.user.clear(input);
  await typeInto(page, "/media", "/new");
  await press(page.user, page.saveFor("/media"));

  await waitFor(() => {
    expect(callsTo("GET", MAPPINGS)).toHaveLength(2);
    expect(page.client.isFetching()).toBe(0);
  });
  expect(page.inputFor("/media")?.value).toBe("/new");
});

test("a save that was refused leaves the typed path in the field to be corrected", async () => {
  answerReads(viewOf(lineFor("/media")));
  answerSaves({
    "/media": { outcome: "refused", refusal: "nothingResolved", tried: ["/wrong/media"] },
  });

  const page = await mount();
  await typeInto(page, "/media", "/wrong/media");
  await press(page.user, page.saveFor("/media"));

  await waitFor(() => {
    expect(page.client.isMutating()).toBe(0);
  });
  expect(page.inputFor("/media")?.value).toBe("/wrong/media");
});

test("the field and the control cannot act while that folder's save is in flight", async () => {
  answerReads(viewOf(lineFor("/media")));
  const save = Promise.withResolvers<FolderMappingSaveResult>();
  answerSaves({ "/media": save.promise });

  const page = await mount();
  await typeInto(page, "/media", "/data/media");
  await press(page.user, page.saveFor("/media"));

  expect(page.inputFor("/media")?.hasAttribute("disabled")).toBe(true);
  expect(page.saveFor("/media")?.getAttribute("aria-disabled")).toBe("true");
  expect(page.promptFor("/media")?.querySelector("svg.animate-spin")).not.toBeNull();

  save.resolve({ outcome: "refused", refusal: "nothingResolved", tried: ["/data/media"] });

  await waitFor(() => {
    expect(page.saveFor("/media")?.getAttribute("aria-disabled")).toBeNull();
  });
});
