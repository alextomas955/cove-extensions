// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { createElement } from "react";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, hostCalls, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import type { FolderAgreementRootLine, FolderAgreementView } from "../wire";
import {
  FOLDER_AGREEMENT_CANCEL,
  FOLDER_AGREEMENT_CHANGE,
  FOLDER_AGREEMENT_NEEDS_A_PATH,
  FOLDER_AGREEMENT_NOTHING_TO_SETTLE,
  FOLDER_AGREEMENT_PATH,
  FOLDER_AGREEMENT_PATH_HELPER,
  FOLDER_AGREEMENT_SAVE,
  FOLDER_AGREEMENT_SETTLED,
  FOLDER_AGREEMENT_TITLE,
  FOLDER_AGREEMENT_UNREADABLE,
  FOLDER_AGREEMENT_WITHDRAW,
  FOLDER_NOTHING_RESOLVED,
  FOLDER_SAVE_STORED,
} from "./settingsCopy";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { FolderAgreementSection } = await import("./FolderAgreementSection");
const { useFolderAgreement } = await import("./useFolderAgreement");

function Section() {
  const folders = useFolderAgreement();
  return createElement(FolderAgreementSection, { folders, lines: folders.view?.roots ?? [] });
}

const MAPPINGS = "addressing/folder-mappings";

// GET answers taken in order, so a re-read can answer differently from the first read.
let reads: (FolderAgreementView | Error)[] = [];

let saves: Record<string, unknown> = {};

beforeEach(() => {
  resetHost();
  onRoute("GET", MAPPINGS, () => {
    const answer = reads.shift();
    if (answer === undefined) return Promise.reject(new Error("no read arranged"));
    return answer instanceof Error ? Promise.reject(answer) : jsonResponse(answer);
  });
  onRoute("PUT", MAPPINGS, (call) => {
    const root = (call.body as { coveRoot: string }).coveRoot;
    const answer = saves[root];
    if (answer === undefined) return Promise.reject(new Error(`no save arranged for ${root}`));
    return Promise.resolve(answer).then((value) => jsonResponse(value));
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
  return { root, refusal: "nothingResolved", pathsTried, mapping };
}

function settledLineFor(root: string, mapping: string): FolderAgreementRootLine {
  return { root, refusal: null, pathsTried: [], mapping };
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

  const prompts = () => screen.queryAllByRole("listitem").filter((item) => item.dataset.root);
  const promptFor = (root: string) => prompts().find((item) => item.dataset.root === root);
  const buttonsFor = (root: string) => {
    const row = promptFor(root);
    return row === undefined ? [] : within(row).queryAllByRole("button");
  };
  // The options row the section is drawn as. Its name starts with its title.
  const row = () =>
    screen.getByRole("button", { name: (name) => name.startsWith(FOLDER_AGREEMENT_TITLE) });
  return {
    user,
    client,
    container,
    row,
    open: () => user.click(row()),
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
    changeFor: (root: string) => {
      const row = promptFor(root);
      return row === undefined
        ? null
        : within(row).queryByRole("button", { name: `${FOLDER_AGREEMENT_CHANGE} ${root}` });
    },
    cancelFor: (root: string) => {
      const row = promptFor(root);
      return row === undefined
        ? null
        : within(row).queryByRole("button", { name: `${FOLDER_AGREEMENT_CANCEL} ${root}` });
    },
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

test.each([
  { listed: "a settled folder", line: settledLineFor("/media", "/data/media"), opened: "false" },
  { listed: "a folder that needs a path", line: lineFor("/media"), opened: "true" },
])(
  "the row counts the folders it lists, and opens by itself for $listed",
  async ({ line, opened }) => {
    reads = [viewOf(line, settledLineFor("/films", "/data/films"))];

    const page = await mount();

    expect(page.row().textContent).toBe(`${FOLDER_AGREEMENT_TITLE}2 folders.`);
    expect(page.row().getAttribute("aria-expanded")).toBe(opened);
  },
);

test("a folder whose stated path is working reads as settled, with its field behind the disclosure", async () => {
  reads = [viewOf(settledLineFor("/media", "/data/media"))];

  const page = await mount();
  await page.open();

  expect(page.prompts().length).toBe(1);
  expect(page.text()).toContain(FOLDER_AGREEMENT_SETTLED);
  expect(page.text()).toContain("/data/media");
  expect(page.inputFor("/media")).toBeNull();

  await press(page.user, page.changeFor("/media"));

  expect(page.inputFor("/media")).not.toBeNull();
  expect(page.saveFor("/media")?.textContent).toContain(FOLDER_AGREEMENT_SAVE);

  await press(page.user, page.cancelFor("/media"));

  expect(page.inputFor("/media")).toBeNull();
  expect(page.changeFor("/media")).not.toBeNull();
});

test("Change opens and focuses the field holding the path in force, so saving it unedited keeps that path", async () => {
  reads = [viewOf(settledLineFor("/media", "/data/media"))];
  saves = { "/media": { outcome: "stored", refusal: null, tried: ["/data/media/scene/clip.mp4"] } };

  const page = await mount();
  await page.open();
  expect(page.changeFor("/media")?.getAttribute("aria-expanded")).toBe("false");
  await press(page.user, page.changeFor("/media"));

  expect(page.cancelFor("/media")?.getAttribute("aria-expanded")).toBe("true");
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
  await page.open();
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

test("a settled folder with no stated path shows no arrow to a path it does not have", async () => {
  reads = [viewOf({ root: "/clips", refusal: null, pathsTried: [], mapping: null })];

  const page = await mount();
  await page.open();

  expect(page.text()).toContain("/clips");
  expect(page.text()).not.toContain("→");
});

test("each row's controls name the folder they act on", async () => {
  reads = [viewOf(lineFor("/media"), lineFor("/archive"))];

  await mount();

  expect(screen.getByRole("button", { name: `${FOLDER_AGREEMENT_SAVE} /media` })).toBeDefined();
  expect(screen.getByRole("button", { name: `${FOLDER_AGREEMENT_SAVE} /archive` })).toBeDefined();
});

test("a folder nothing resolved for and one whose path works show a field each", async () => {
  reads = [viewOf(lineFor("/archive"), settledLineFor("/media", "/data/media"))];
  let settle: (result: unknown) => void = () => undefined;
  saves = {
    "/archive": new Promise((resolve) => {
      settle = resolve;
    }),
  };

  const page = await mount();
  await press(page.user, page.changeFor("/media"));
  expect(page.inputFor("/archive")).not.toBeNull();
  expect(page.inputFor("/media")).not.toBeNull();

  await typeInto(page, "/archive", "/data/archive");
  await press(page.user, page.saveFor("/archive"));

  expect(page.saveFor("/media")?.getAttribute("aria-disabled")).toBe("true");

  settle({ outcome: "refused", refusal: "nothingResolved", tried: ["/data/archive"] });

  await waitFor(() => {
    expect(page.saveFor("/media")?.getAttribute("aria-disabled")).toBeNull();
  });
});

test("a folder with nothing to ask about states it and offers no field", async () => {
  reads = [viewOf({ root: "/empty", refusal: "noFileToProbeWith", pathsTried: [], mapping: null })];

  const page = await mount();
  await page.open();

  expect(page.prompts().length).toBe(1);
  expect(page.text()).toContain(FOLDER_AGREEMENT_NOTHING_TO_SETTLE);
  expect(page.inputFor("/empty")).toBeNull();
  expect(page.saveFor("/empty")).toBeNull();
});

test("a folder with a stated path and nothing to probe with offers only the withdrawal", async () => {
  reads = [
    viewOf({
      root: "/media",
      refusal: "noFileToProbeWith",
      pathsTried: [],
      mapping: "/data/media",
    }),
  ];

  const page = await mount();
  await page.open();

  expect(page.text()).toContain("/data/media");
  expect(page.inputFor("/media")).toBeNull();
  expect(page.buttonNamesFor("/media")).toEqual([`${FOLDER_AGREEMENT_WITHDRAW} /media`]);
});

test("pressing that withdrawal sends no path, whatever is left typed under the folder", async () => {
  const withdrawable: FolderAgreementRootLine = {
    root: "/media",
    refusal: "noFileToProbeWith",
    pathsTried: [],
    mapping: "/data/media",
  };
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

  await press(page.user, page.changeFor("/media"));

  expect(page.inputFor("/media")?.value).toBe("/data/media");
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
  let settle: (result: unknown) => void = () => undefined;
  saves = {
    "/media": new Promise((resolve) => {
      settle = resolve;
    }),
  };

  const page = await mount();
  await typeInto(page, "/media", "/data/media");
  await press(page.user, page.saveFor("/media"));

  expect(page.inputFor("/media")?.hasAttribute("disabled")).toBe(true);
  expect(page.saveFor("/media")?.getAttribute("aria-disabled")).toBe("true");
  expect(page.promptFor("/media")?.querySelector("svg.animate-spin")).not.toBeNull();

  settle({ outcome: "refused", refusal: "nothingResolved", tried: ["/data/media"] });

  await waitFor(() => {
    expect(page.saveFor("/media")?.getAttribute("aria-disabled")).toBeNull();
  });
});

test("a read that failed says so rather than reading as a page with no problems", async () => {
  reads = [new Error("the read did not answer")];

  const page = await mount();

  expect(page.row().getAttribute("aria-expanded")).toBe("true");
  expect(screen.getByText(FOLDER_AGREEMENT_UNREADABLE)).toBeTruthy();
  expect(page.prompts().length).toBe(0);

  reads = [viewOf(lineFor("/media"))];
  await press(page.user, screen.getByRole("button", { name: "Try again" }));

  expect(await screen.findByText("/media")).toBeTruthy();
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

test("a hairline closes a row's state off from what can be done about it", async () => {
  reads = [viewOf(lineFor("/media"))];

  const page = await mount();

  const divided = page.saveFor("/media")?.closest(".border-t");
  expect(divided, "the row's control is separated from its state by spacing alone").not.toBeNull();
  expect([...(divided?.classList ?? [])]).toEqual(
    expect.arrayContaining(["border-t", "border-border"]),
  );
});
