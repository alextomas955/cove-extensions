// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, screen, waitFor, within } from "@testing-library/react";

import { resetHost } from "../common/lib/testHost";
import {
  FOLDER_AGREEMENT_NEEDS_A_PATH,
  FOLDER_AGREEMENT_NOTHING_TO_SETTLE,
  FOLDER_AGREEMENT_WITHDRAW,
  FOLDER_NOTHING_RESOLVED,
} from "./settingsCopy";
import {
  mount,
  settledLineFor,
  lineFor,
  viewOf,
  answerReads,
  press,
  typeInto,
  answerSaves,
  lineWithNoVideoFor,
  puts,
} from "./testFolderList";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(resetHost);

afterEach(cleanup);

test("one unresolved folder shows one prompt, naming it, its state and the path that was tried", async () => {
  answerReads(viewOf(lineFor("/media")));

  const page = await mount();

  expect(page.prompts().length).toBe(1);
  expect(page.text()).toContain("/media");
  expect(page.text()).toContain(FOLDER_AGREEMENT_NEEDS_A_PATH);
  expect(page.text()).toContain(FOLDER_NOTHING_RESOLVED);
  await press(page.user, screen.getByRole("button", { name: "Paths Cove tried (1)" }));
  expect(page.text()).toContain("/media/scene/clip.mp4");

  // A mark beside the state's word, as every other status pill the product draws carries one.
  expect(
    page.promptFor("/media")?.querySelector("svg"),
    "the row's state pill says it with a tint and a word alone",
  ).not.toBe(null);
});

test("two unresolved folders show two prompts, each with its own field", async () => {
  answerReads(viewOf(lineFor("/media"), lineFor("/archive")));

  const page = await mount();

  expect(page.roots()).toEqual(["/media", "/archive"]);
  expect(page.inputFor("/media")).not.toBeNull();
  expect(page.inputFor("/archive")).not.toBeNull();
});

test("a folder whose path works shows the path, and opens its field in place", async () => {
  answerReads(viewOf(settledLineFor("/media", "/data/media")));

  const page = await mount();

  const row = page.promptFor("/media");
  expect(within(row ?? page.container).getByText("/data/media")).toBeDefined();
  expect(within(row ?? page.container).getByText("Set by you")).toBeDefined();
  expect(page.inputFor("/media")).toBeNull();

  await press(page.user, page.changeFor("/media"));
  expect(page.inputFor("/media")).not.toBeNull();

  await press(page.user, page.closeFor("/media"));
  expect(page.inputFor("/media")).toBeNull();
  expect(document.activeElement).toBe(page.changeFor("/media"));
});

test("a path Cove found itself is shown without the words about a set one, and cannot be removed", async () => {
  answerReads(viewOf({ ...settledLineFor("/media", "/data/media"), mapping: null }));

  const page = await mount();
  expect(screen.queryByText("Set by you")).toBeNull();

  await press(page.user, page.changeFor("/media"));
  expect(page.inputFor("/media")?.value).toBe("/data/media");
  expect(page.removeFor("/media")).toBeNull();
});

test("a row that holds an unsaved path offers Cancel, which drops the path and closes it", async () => {
  answerReads(viewOf(settledLineFor("/media", "/data/media")));

  const page = await mount();
  await press(page.user, page.changeFor("/media"));
  await typeInto(page, "/media", "/scenes");
  expect(page.closeFor("/media")).toBeNull();

  await press(page.user, page.cancelFor("/media"));
  expect(page.inputFor("/media")).toBeNull();

  await press(page.user, page.changeFor("/media"));
  expect(page.inputFor("/media")?.value).toBe("/data/media");
  expect(puts()).toEqual([]);
});

test("Change opens and focuses the field holding the path in force, which cannot be saved unedited", async () => {
  answerReads(viewOf(settledLineFor("/media", "/data/media")));

  const page = await mount();
  expect(page.changeFor("/media")?.getAttribute("aria-expanded")).toBe("false");
  await press(page.user, page.changeFor("/media"));

  expect(page.closeFor("/media")?.getAttribute("aria-expanded")).toBe("true");
  expect(document.activeElement).toBe(page.inputFor("/media"));
  expect(page.inputFor("/media")?.value).toBe("/data/media");

  await press(page.user, page.saveFor("/media"));

  expect(page.saveFor("/media")?.title).toBe("Save /media. The path is not changed.");
  expect(puts()).toEqual([]);
});

test("a set path of a folder that is no longer a library path can only be removed", async () => {
  answerReads(
    viewOf({ ...settledLineFor("/old", "/data/old"), state: "noLongerALibraryPath" }),
    viewOf(),
  );
  answerSaves({ "/old": { outcome: "removed", refusal: null, tried: [] } });

  const page = await mount();
  expect(screen.getByText("No longer a Cove library path")).toBeDefined();
  expect(page.buttonNamesFor("/old")).toEqual(["Remove this path /old"]);

  await press(page.user, page.removeFor("/old"));
  await waitFor(() => {
    expect(page.roots()).toEqual([]);
  });
  expect(puts()[0].body).toEqual({ coveRoot: "/old", instancePath: "" });
});

test("Cancel on a set path that does not work brings the path and its removal back", async () => {
  answerReads(viewOf(lineFor("/films", ["/movies"], "/movies")));
  answerSaves({
    "/films": { outcome: "refused", refusal: "nothingResolved", tried: ["/movies/new"] },
  });

  const page = await mount();
  expect(page.cancelFor("/films")).toBeNull();
  await typeInto(page, "/films", "/new");
  expect(page.removeFor("/films")).toBeNull();
  await press(page.user, page.saveFor("/films"));
  expect(await screen.findByText(/files at \/movies\/new\./)).toBeDefined();

  await press(page.user, page.cancelFor("/films"));

  expect(page.inputFor("/films")?.value).toBe("/movies");
  expect(page.removeFor("/films")).not.toBeNull();
  expect(screen.queryByText(/files at \/movies\/new\./)).toBeNull();
  expect(page.cancelFor("/films")).toBeNull();
  expect(document.activeElement).toBe(page.inputFor("/films"));
});

test.each([
  { state: "notFoundInWhisparr", words: "Not found, no path needed", opens: true },
  { state: "noScannedVideo", words: "No scanned video, no path needed", opens: false },
  {
    state: "notRead",
    words: "Cove could not read this path. Select Check again above.",
    opens: false,
  },
] as const)("a folder in the state $state says so in the place of a path", async (each) => {
  answerReads(viewOf({ ...lineFor("/media", []), state: each.state }));

  const page = await mount();

  expect(screen.getByText(each.words)).toBeDefined();
  expect(page.changeFor("/media") !== null).toBe(each.opens);
});

test("a folder with nothing to ask about states it and offers no field", async () => {
  answerReads(viewOf(lineWithNoVideoFor("/empty", null)));

  const page = await mount();

  expect(page.prompts().length).toBe(1);
  expect(page.text()).toContain(FOLDER_AGREEMENT_NOTHING_TO_SETTLE);
  expect(page.inputFor("/empty")).toBeNull();
  expect(page.saveFor("/empty")).toBeNull();
});

test("a folder with a stated path and nothing to probe with offers only the withdrawal", async () => {
  answerReads(viewOf(lineWithNoVideoFor("/media", "/data/media")));

  const page = await mount();

  expect(page.text()).toContain("/data/media");
  expect(page.inputFor("/media")).toBeNull();
  expect(page.buttonNamesFor("/media")).toEqual([`${FOLDER_AGREEMENT_WITHDRAW} /media`]);
});

test("a save that resolved removes its own prompt and leaves the other standing", async () => {
  answerReads(viewOf(lineFor("/media"), lineFor("/archive")), viewOf(lineFor("/archive")));
  answerSaves({ "/media": { outcome: "stored", refusal: null, tried: ["/data/media"] } });

  const page = await mount();
  await typeInto(page, "/media", "/data/media");
  await press(page.user, page.saveFor("/media"));

  await waitFor(() => {
    expect(page.roots()).toEqual(["/archive"]);
  });
});

test("no row asks for an accent control, whatever each row is asking for", async () => {
  answerReads(viewOf(lineFor("/media"), settledLineFor("/films", "/data/films")));

  await mount();

  const buttons = screen.getAllByRole("button");
  expect(buttons.length, "the section offers nothing to press").toBeGreaterThan(1);
  expect(
    buttons.filter((button) => button.classList.contains("bg-accent")),
    "a row asks for an accent control, which would make the whole section accent",
  ).toEqual([]);
});
