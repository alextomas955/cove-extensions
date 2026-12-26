// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { createElement } from "react";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, hostCalls, onRoute, resetHost } from "../common/lib/testHost";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import type {
  FolderAgreementRootLine,
  FolderAgreementView,
  FolderMappingSaveResult,
} from "../wire";
import {
  FOLDER_AGREEMENT_NEEDS_A_PATH,
  FOLDER_AGREEMENT_NOTHING_TO_SETTLE,
  FOLDER_AGREEMENT_PATH,
  FOLDER_AGREEMENT_SAVE,
  FOLDER_AGREEMENT_WITHDRAW,
  FOLDER_NOTHING_RESOLVED,
  FOLDER_SAVE_STORED,
} from "./settingsCopy";
import { FolderList } from "./FolderAgreementSection";
import { useFolderAgreement } from "./useFolderAgreement";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

function Section() {
  const folders = useFolderAgreement();
  return createElement(FolderList, {
    folders,
    lines: folders.view?.roots ?? [],
    asked: [],
    checkAgainOffered: true,
  });
}

const MAPPINGS = "addressing/folder-mappings";

// Taken in order, so a re-read can answer differently from the first read.
function answerReads(...answers: (FolderAgreementView | Error)[]): void {
  onRoute("GET", MAPPINGS, () => {
    const answer = answers.shift();
    if (answer === undefined) return Promise.reject(new Error("no read arranged"));
    return answer instanceof Error ? Promise.reject(answer) : answer;
  });
}

function answerSaves(
  answers: Partial<Record<string, FolderMappingSaveResult | Promise<FolderMappingSaveResult>>>,
): void {
  onRoute("PUT", MAPPINGS, (call) => {
    const root = (call.body as { coveRoot: string }).coveRoot;
    const answer = answers[root];
    if (answer === undefined) return Promise.reject(new Error(`no save arranged for ${root}`));
    return answer;
  });
}

beforeEach(resetHost);
afterEach(cleanup);

function lineFor(
  root: string,
  pathsTried: string[] = [`${root}/scene/clip.mp4`],
  mapping: string | null = null,
): FolderAgreementRootLine {
  return {
    root,
    state: "needsPath",
    instancePath: null,
    refusal: "nothingResolved",
    pathsTried,
    mapping,
  };
}

function settledLineFor(root: string, mapping: string): FolderAgreementRootLine {
  return { root, state: "found", instancePath: mapping, refusal: null, pathsTried: [], mapping };
}

function lineWithNoVideoFor(root: string, mapping: string | null): FolderAgreementRootLine {
  return {
    root,
    state: "needsScannedVideo",
    instancePath: null,
    refusal: "noFileToProbeWith",
    pathsTried: [],
    mapping,
  };
}

function viewOf(...roots: FolderAgreementRootLine[]): FolderAgreementView {
  return { roots };
}

async function mount() {
  const user = userEvent.setup();
  const client = createTestQueryClient();
  const { container } = render(withQueryClient(createElement(Section), client));
  await waitFor(() => {
    expect(callsTo("GET", MAPPINGS)).toHaveLength(1);
    expect(client.isFetching(), "the first read never answered").toBe(0);
  });

  const prompts = () => [...container.querySelectorAll<HTMLElement>("[data-root]")];
  const promptFor = (root: string) => prompts().find((item) => item.dataset.root === root);
  const buttonsFor = (root: string) => {
    const row = promptFor(root);
    return row === undefined ? [] : within(row).queryAllByRole("button");
  };
  return {
    user,
    client,
    container,
    prompts,
    promptFor,
    roots: () => prompts().map((item) => item.dataset.root),
    inputFor: (root: string) =>
      screen.queryByRole<HTMLInputElement>("textbox", {
        name: `${FOLDER_AGREEMENT_PATH}: ${root}`,
      }),
    saveFor: (root: string) =>
      buttonsFor(root).find((button) =>
        button.getAttribute("aria-label")?.startsWith(`${FOLDER_AGREEMENT_SAVE} ${root}`),
      ) ?? null,
    removeFor: (root: string) =>
      screen.queryByRole("button", { name: `${FOLDER_AGREEMENT_WITHDRAW} ${root}` }),
    changeFor: (root: string) =>
      screen.queryByRole("button", { name: `Change Library path ${root}` }),
    closeFor: (root: string) =>
      screen.queryByRole("button", { name: `Close Library path ${root}` }),
    cancelFor: (root: string) =>
      screen.queryByRole("button", { name: `Cancel Library path ${root}` }),
    buttonNamesFor: (root: string) =>
      buttonsFor(root).map((button) => button.getAttribute("aria-label") ?? button.textContent),
    text: () => container.textContent,
  };
}

async function typeInto(page: Awaited<ReturnType<typeof mount>>, root: string, value: string) {
  const input = page.inputFor(root);
  if (input === null) throw new Error(`No path field found under ${root}`);
  await page.user.type(input, value);
}

async function press(user: ReturnType<typeof userEvent.setup>, button: HTMLElement | null) {
  if (button === null) throw new Error("No control found to press");
  await user.click(button);
}

const puts = () => hostCalls.filter((call) => call.method === "PUT");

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
