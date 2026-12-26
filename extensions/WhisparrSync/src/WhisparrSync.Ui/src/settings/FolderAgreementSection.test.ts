// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { createElement } from "react";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, hostCalls, onRoute, resetHost } from "../common/lib/testHost";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import { READ_IS_STALE } from "../common/ui/copy";
import type {
  FolderAgreementRootLine,
  FolderAgreementView,
  FolderMappingSaveResult,
} from "../wire";
import {
  FOLDER_AGREEMENT_NEEDS_A_PATH,
  FOLDER_AGREEMENT_NOTHING_TO_SETTLE,
  FOLDER_AGREEMENT_PATH,
  FOLDER_AGREEMENT_PATH_HELPER,
  FOLDER_AGREEMENT_SAVE,
  FOLDER_AGREEMENT_UNREADABLE,
  FOLDER_AGREEMENT_WITHDRAW,
  FOLDER_NOTHING_RESOLVED,
  FOLDER_SAVE_STORED,
} from "./settingsCopy";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { FolderRows } = await import("./FolderAgreementSection");
const { useFolderAgreement } = await import("./useFolderAgreement");

function Section() {
  const folders = useFolderAgreement();
  return createElement(FolderRows, { folders, lines: folders.view?.roots ?? [] });
}

const MAPPINGS = "addressing/folder-mappings";

// GET answers taken in order, so a re-read can answer differently from the first read.
let reads: (FolderAgreementView | Error)[] = [];

let saves: Partial<Record<string, FolderMappingSaveResult | Promise<FolderMappingSaveResult>>> = {};

beforeEach(() => {
  resetHost();
  onRoute("GET", MAPPINGS, () => {
    const answer = reads.shift();
    if (answer === undefined) return Promise.reject(new Error("no read arranged"));
    return answer instanceof Error ? Promise.reject(answer) : answer;
  });
  onRoute("PUT", MAPPINGS, (call) => {
    const root = (call.body as { coveRoot: string }).coveRoot;
    const answer = saves[root];
    if (answer === undefined) return Promise.reject(new Error(`no save arranged for ${root}`));
    return answer;
  });
});

afterEach(() => {
  cleanup();
  reads = [];
  saves = {};
});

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
    // The last control on a row: the row's own save or withdrawal, never the disclosure that
    // opens the field above it.
    saveFor: (root: string) => buttonsFor(root).at(-1) ?? null,
    changeFor: (root: string) => screen.queryByRole("button", { name: `Change Folder ${root}` }),
    closeFor: (root: string) => screen.queryByRole("button", { name: `Close Folder ${root}` }),
    cancelFor: (root: string) => screen.queryByRole("button", { name: `Cancel Folder ${root}` }),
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

test("a page with every folder resolved shows nothing at all", async () => {
  reads = [viewOf()];

  const page = await mount();

  expect(page.prompts().length).toBe(0);
  expect(page.text()).toBe("");
});

test("one unresolved folder shows one prompt, naming it, its state and the path that was tried", async () => {
  reads = [viewOf(lineFor("/media"))];

  const page = await mount();

  expect(page.prompts().length).toBe(1);
  expect(page.text()).toContain("/media");
  expect(page.text()).toContain(FOLDER_AGREEMENT_NEEDS_A_PATH);
  expect(page.text()).toContain(FOLDER_NOTHING_RESOLVED);
  await press(
    page.user,
    screen.getByRole("button", { name: "Paths Cove asked Whisparr about (1)" }),
  );
  expect(page.text()).toContain("/media/scene/clip.mp4");

  // A mark beside the state's word, as every other status pill the product draws carries one.
  expect(
    page.promptFor("/media")?.querySelector("svg"),
    "the row's state pill says it with a tint and a word alone",
  ).not.toBe(null);
});

test("two unresolved folders show two prompts, each with its own field", async () => {
  reads = [viewOf(lineFor("/media"), lineFor("/archive"))];

  const page = await mount();

  expect(page.roots()).toEqual(["/media", "/archive"]);
  expect(page.inputFor("/media")).not.toBeNull();
  expect(page.inputFor("/archive")).not.toBeNull();
});

test("a folder whose path works shows the path, and opens its field in place", async () => {
  reads = [viewOf(settledLineFor("/media", "/data/media"))];

  const page = await mount();

  expect(page.text()).toBe("Folder /media/data/media in WhisparrChange");
  expect(page.inputFor("/media")).toBeNull();

  await press(page.user, page.changeFor("/media"));
  expect(page.inputFor("/media")).not.toBeNull();

  await press(page.user, page.closeFor("/media"));
  expect(page.inputFor("/media")).toBeNull();
  expect(document.activeElement).toBe(page.changeFor("/media"));
});

test("a row that holds an unsaved path offers Cancel, which drops the path and closes it", async () => {
  reads = [viewOf(settledLineFor("/media", "/data/media"))];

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

test("Change opens and focuses the field holding the path in force, so saving it unedited keeps that path", async () => {
  reads = [viewOf(settledLineFor("/media", "/data/media"))];
  saves = { "/media": { outcome: "stored", refusal: null, tried: ["/data/media/scene/clip.mp4"] } };

  const page = await mount();
  expect(page.changeFor("/media")?.getAttribute("aria-expanded")).toBe("false");
  await press(page.user, page.changeFor("/media"));

  expect(page.closeFor("/media")?.getAttribute("aria-expanded")).toBe("true");
  expect(document.activeElement).toBe(page.inputFor("/media"));
  expect(page.inputFor("/media")?.value).toBe("/data/media");
  expect(screen.getByText(FOLDER_AGREEMENT_PATH_HELPER)).toBeDefined();

  await press(page.user, page.saveFor("/media"));

  await waitFor(() => {
    expect(puts()[0]?.body).toEqual({ coveRoot: "/media", instancePath: "/data/media" });
  });
});

test("saving under a working path with the field cleared withdraws it", async () => {
  reads = [viewOf(settledLineFor("/media", "/data/media")), viewOf()];
  saves = { "/media": { outcome: "removed", refusal: null, tried: [] } };

  const page = await mount();
  await press(page.user, page.changeFor("/media"));
  const input = page.inputFor("/media");
  if (input === null) throw new Error("No path field found under /media");
  await page.user.clear(input);
  await press(page.user, page.saveFor("/media"));

  await waitFor(() => {
    expect(page.prompts().length).toBe(0);
  });
  expect(puts()[0].body).toEqual({ coveRoot: "/media", instancePath: "" });
});

test("a field with no path in force has a visible label and no blank-field advice", async () => {
  reads = [viewOf(lineFor("/media"))];

  const page = await mount();

  expect(screen.getByText(FOLDER_AGREEMENT_PATH, { selector: "label" })).toBeDefined();
  expect(page.inputFor("/media")?.getAttribute("placeholder")).toBeNull();
  expect(screen.queryByText(FOLDER_AGREEMENT_PATH_HELPER)).toBeNull();
});

test("each row's controls name the folder they act on", async () => {
  reads = [viewOf(lineFor("/media"), lineFor("/archive"))];

  await mount();

  expect(screen.getByRole("button", { name: `${FOLDER_AGREEMENT_SAVE} /media` })).toBeDefined();
  expect(screen.getByRole("button", { name: `${FOLDER_AGREEMENT_SAVE} /archive` })).toBeDefined();
});

test("a folder nothing resolved for and one whose path works show a field each", async () => {
  reads = [viewOf(lineFor("/archive"), settledLineFor("/media", "/data/media"))];
  const save = Promise.withResolvers<FolderMappingSaveResult>();
  saves = { "/archive": save.promise };

  const page = await mount();
  await press(page.user, page.changeFor("/media"));
  expect(page.inputFor("/archive")).not.toBeNull();
  expect(page.inputFor("/media")).not.toBeNull();

  await typeInto(page, "/archive", "/data/archive");
  await press(page.user, page.saveFor("/archive"));

  expect(page.saveFor("/media")?.getAttribute("aria-disabled")).toBe("true");

  save.resolve({ outcome: "refused", refusal: "nothingResolved", tried: ["/data/archive"] });

  await waitFor(() => {
    expect(page.saveFor("/media")?.getAttribute("aria-disabled")).toBeNull();
  });
});

test("a folder with nothing to ask about states it and offers no field", async () => {
  reads = [viewOf(lineWithNoVideoFor("/empty", null))];

  const page = await mount();

  expect(page.prompts().length).toBe(1);
  expect(page.text()).toContain(FOLDER_AGREEMENT_NOTHING_TO_SETTLE);
  expect(page.inputFor("/empty")).toBeNull();
  expect(page.saveFor("/empty")).toBeNull();
});

test("a folder with a stated path and nothing to probe with offers only the withdrawal", async () => {
  reads = [viewOf(lineWithNoVideoFor("/media", "/data/media"))];

  const page = await mount();

  expect(page.text()).toContain("/data/media");
  expect(page.inputFor("/media")).toBeNull();
  expect(page.buttonNamesFor("/media")).toEqual([`${FOLDER_AGREEMENT_WITHDRAW} /media`]);
});

test("pressing that withdrawal sends no path, whatever is left typed under the folder", async () => {
  const withdrawable = lineWithNoVideoFor("/media", "/data/media");
  // The draft survives the re-read that turns /media into a line with no field. So the press below
  // meets a draft nothing on screen can reach.
  reads = [viewOf(lineFor("/media"), lineFor("/archive")), viewOf(withdrawable)];
  saves = { "/archive": { outcome: "stored", refusal: null, tried: ["/data/archive"] } };

  const page = await mount();
  await typeInto(page, "/media", "/typed/earlier");
  await typeInto(page, "/archive", "/data/archive");
  await press(page.user, page.saveFor("/archive"));

  await waitFor(() => {
    expect(page.buttonNamesFor("/media")).toEqual([`${FOLDER_AGREEMENT_WITHDRAW} /media`]);
  });

  saves = { "/media": { outcome: "removed", refusal: null, tried: [] } };
  await press(page.user, page.saveFor("/media"));

  await waitFor(() => {
    expect(puts()[1]?.body).toEqual({ coveRoot: "/media", instancePath: "" });
  });
});

test("saving sends the folder it is under and the path that was typed, and nothing else", async () => {
  reads = [viewOf(lineFor("/media"), lineFor("/archive"))];
  saves = { "/media": { outcome: "refused", refusal: "nothingResolved", tried: ["/data/media"] } };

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
  reads = [viewOf(lineFor("/media"))];
  saves = {
    "/media": { outcome: "refused", refusal: "nothingResolved", tried: ["/wrong/media"] },
  };

  const page = await mount();
  await typeInto(page, "/media", "/wrong");
  await press(page.user, page.saveFor("/media"));

  const answer = await screen.findByText(
    "Whisparr has no file of the right size under /wrong/media. Check the path and save again.",
  );
  expect(answer.style.color).toBe("var(--color-red-400)");
  expect(page.prompts().length).toBe(1);
});

test("a stored path reads as a success, and Change then opens the field holding it", async () => {
  reads = [viewOf(lineFor("/media")), viewOf(settledLineFor("/media", "/data/media"))];
  saves = { "/media": { outcome: "stored", refusal: null, tried: ["/data/media"] } };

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

test("a saved path stays in its field when the folders could not be read again", async () => {
  reads = [viewOf(settledLineFor("/media", "/data/media")), new Error("nothing answered")];
  saves = { "/media": { outcome: "stored", refusal: null, tried: ["/new"] } };

  const page = await mount();
  await press(page.user, page.changeFor("/media"));
  const input = page.inputFor("/media");
  if (input === null) throw new Error("No path field found under /media");
  await page.user.clear(input);
  await typeInto(page, "/media", "/new");
  await press(page.user, page.saveFor("/media"));

  expect(await screen.findByText(READ_IS_STALE)).toBeDefined();
  expect(page.inputFor("/media")?.value).toBe("/new");
});

test("a save that was refused leaves the typed path in the field to be corrected", async () => {
  reads = [viewOf(lineFor("/media"))];
  saves = { "/media": { outcome: "refused", refusal: "nothingResolved", tried: ["/wrong/media"] } };

  const page = await mount();
  await typeInto(page, "/media", "/wrong/media");
  await press(page.user, page.saveFor("/media"));

  await waitFor(() => {
    expect(page.client.isMutating()).toBe(0);
  });
  expect(page.inputFor("/media")?.value).toBe("/wrong/media");
});

test("a save that resolved removes its own prompt and leaves the other standing", async () => {
  reads = [viewOf(lineFor("/media"), lineFor("/archive")), viewOf(lineFor("/archive"))];
  saves = { "/media": { outcome: "stored", refusal: null, tried: ["/data/media"] } };

  const page = await mount();
  await typeInto(page, "/media", "/data/media");
  await press(page.user, page.saveFor("/media"));

  await waitFor(() => {
    expect(page.roots()).toEqual(["/archive"]);
  });
});

test("the field and the control cannot act while that folder's save is in flight", async () => {
  reads = [viewOf(lineFor("/media"))];
  const save = Promise.withResolvers<FolderMappingSaveResult>();
  saves = { "/media": save.promise };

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

test("a read that failed says so rather than reading as a page with no problems", async () => {
  reads = [new Error("the read did not answer")];

  const page = await mount();

  expect(screen.getByText(FOLDER_AGREEMENT_UNREADABLE)).toBeTruthy();
  expect(page.prompts().length).toBe(0);

  reads = [viewOf(lineFor("/media"))];
  await press(page.user, screen.getByRole("button", { name: "Try again" }));

  expect(await screen.findByText("Folder /media")).toBeTruthy();
});

test("no row asks for an accent control, whatever each row is asking for", async () => {
  reads = [viewOf(lineFor("/media"), settledLineFor("/films", "/data/films"))];

  await mount();

  const buttons = screen.getAllByRole("button");
  expect(buttons.length, "the section offers nothing to press").toBeGreaterThan(1);
  expect(
    buttons.filter((button) => button.classList.contains("bg-accent")),
    "a row asks for an accent control, which would make the whole section accent",
  ).toEqual([]);
});
