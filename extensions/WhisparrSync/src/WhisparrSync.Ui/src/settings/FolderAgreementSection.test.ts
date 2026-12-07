// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { createElement, type ReactNode } from "react";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, hostCalls, onRoute, resetHost } from "../common/lib/testHost";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import { jsonResponse } from "../common/lib/testResponses";
import type { FolderAgreementRootLine, FolderAgreementView } from "../wire";
import {
  FOLDER_AGREEMENT_CHANGE,
  FOLDER_AGREEMENT_NEEDS_A_PATH,
  FOLDER_AGREEMENT_NOTHING_TO_SETTLE,
  FOLDER_AGREEMENT_PATH,
  FOLDER_AGREEMENT_SAVE,
  FOLDER_AGREEMENT_SETTLED,
  FOLDER_AGREEMENT_UNREADABLE,
  FOLDER_AGREEMENT_WITHDRAW,
  FOLDER_NOTHING_RESOLVED,
  FOLDER_SAVE_STORED,
} from "../common/ui/copy";

vi.mock("@cove-extensions/ui-shared", async () => {
  const { createElement: h } = await import("react");
  return {
    SectionCard: (props: { title?: string; description?: string; children: ReactNode }) =>
      h("section", null, props.title, props.description, props.children),
    StatusText: (props: { children: ReactNode }) => h("span", null, props.children),
    Spinner: () => h("span", { "data-spinner": "true" }, "…"),
    // The mark is rendered, not dropped: a stub that discards `icon` lets a pill that carries none
    // pass.
    StatusPill: (props: { icon?: ReactNode; children: ReactNode }) =>
      h("span", null, props.icon, props.children),
    // A real button, because the native disabled attribute decides whether a press can act. The
    // variant is rendered because the section's claim is that it asks for no accent control.
    Button: (props: {
      children: ReactNode;
      disabled?: boolean;
      variant?: string;
      onClick: () => void;
    }) =>
      h(
        "button",
        {
          disabled: props.disabled,
          onClick: props.onClick,
          "data-variant": props.variant ?? "primary",
        },
        props.children,
      ),
    INPUT_CLASS: "",
  };
});

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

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

const { FolderAgreementSection } = await import("./FolderAgreementSection");
const { useFolderAgreement } = await import("./useFolderAgreement");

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

function Page() {
  const agreement = useFolderAgreement();
  return createElement(FolderAgreementSection, {
    read: agreement.read,
    view: agreement.view,
    drafts: agreement.drafts,
    saving: agreement.saving,
    answers: agreement.answers,
    onPathChange: agreement.editPath,
    onSave: agreement.save,
    onWithdraw: agreement.withdraw,
  });
}

async function mount() {
  const user = userEvent.setup();
  const client = createTestQueryClient();
  const { container } = render(withQueryClient(createElement(Page), client));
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
    changeFor: (root: string) => {
      const row = promptFor(root);
      return row === undefined
        ? null
        : within(row).queryByRole("button", { name: FOLDER_AGREEMENT_CHANGE });
    },
    buttonNamesFor: (root: string) => buttonsFor(root).map((button) => button.textContent),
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

test("a folder whose stated path is working reads as settled, with its field behind the disclosure", async () => {
  reads = [viewOf(settledLineFor("/media", "/data/media"))];

  const page = await mount();

  expect(page.prompts().length).toBe(1);
  expect(page.text()).toContain(FOLDER_AGREEMENT_SETTLED);
  expect(page.text()).toContain("/data/media");
  expect(page.inputFor("/media")).toBeNull();

  await press(page.user, page.changeFor("/media"));

  expect(page.inputFor("/media")).not.toBeNull();
  expect(page.saveFor("/media")?.textContent).toContain(FOLDER_AGREEMENT_SAVE);
});

test("saving under a working path with the field left blank withdraws it", async () => {
  reads = [viewOf(settledLineFor("/media", "/data/media")), viewOf()];
  saves = { "/media": { outcome: "removed", refusal: null, tried: [] } };

  const page = await mount();
  await press(page.user, page.changeFor("/media"));
  await press(page.user, page.saveFor("/media"));

  await waitFor(() => {
    expect(page.prompts().length).toBe(0);
  });
  expect(puts()[0].body).toEqual({ coveRoot: "/media", instancePath: "" });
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

  expect(page.saveFor("/media")?.hasAttribute("disabled")).toBe(true);

  settle({ outcome: "refused", refusal: "nothingResolved", tried: ["/data/archive"] });

  await waitFor(() => {
    expect(page.saveFor("/media")?.hasAttribute("disabled")).toBe(false);
  });
});

test("a folder with nothing to ask about states it and offers no field", async () => {
  reads = [viewOf({ root: "/empty", refusal: "noFileToProbeWith", pathsTried: [], mapping: null })];

  const page = await mount();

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

  expect(page.text()).toContain("/data/media");
  expect(page.inputFor("/media")).toBeNull();
  expect(page.buttonNamesFor("/media")).toEqual([FOLDER_AGREEMENT_WITHDRAW]);
});

test("pressing that withdrawal sends no path, whatever is left typed under the folder", async () => {
  const withdrawable: FolderAgreementRootLine = {
    root: "/media",
    refusal: "noFileToProbeWith",
    pathsTried: [],
    mapping: "/data/media",
  };
  // The draft survives the re-read that turns /media into a line with no field, because only the
  // saved folder's draft is cleared. So the press below meets a draft nothing on screen can reach.
  reads = [viewOf(lineFor("/media"), lineFor("/archive")), viewOf(withdrawable)];
  saves = { "/archive": { outcome: "stored", refusal: null, tried: ["/data/archive"] } };

  const page = await mount();
  await typeInto(page, "/media", "/typed/earlier");
  await typeInto(page, "/archive", "/data/archive");
  await press(page.user, page.saveFor("/archive"));

  await waitFor(() => {
    expect(page.buttonNamesFor("/media")).toEqual([FOLDER_AGREEMENT_WITHDRAW]);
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

test("a save that did not resolve leaves the prompt standing and says what was tried", async () => {
  reads = [viewOf(lineFor("/media"))];
  saves = {
    "/media": { outcome: "refused", refusal: "nothingResolved", tried: ["/wrong/media"] },
  };

  const page = await mount();
  await typeInto(page, "/media", "/wrong");
  await press(page.user, page.saveFor("/media"));

  await screen.findByText("/wrong/media", { exact: false });
  expect(page.prompts().length).toBe(1);
});

test("a stored path leaves the field under that folder blank, ready to withdraw it", async () => {
  reads = [viewOf(lineFor("/media")), viewOf(settledLineFor("/media", "/data/media"))];
  saves = { "/media": { outcome: "stored", refusal: null, tried: ["/data/media"] } };

  const page = await mount();
  await typeInto(page, "/media", "/data/media");
  await press(page.user, page.saveFor("/media"));

  await screen.findByText(FOLDER_SAVE_STORED, { exact: false });
  await waitFor(() => {
    expect(page.changeFor("/media")).not.toBeNull();
  });

  await press(page.user, page.changeFor("/media"));

  expect(page.inputFor("/media")?.value).toBe("");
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
  expect(page.saveFor("/media")?.hasAttribute("disabled")).toBe(true);

  settle({ outcome: "refused", refusal: "nothingResolved", tried: ["/data/media"] });

  await waitFor(() => {
    expect(page.saveFor("/media")?.hasAttribute("disabled")).toBe(false);
  });
});

test("a read that failed says so rather than reading as a page with no problems", async () => {
  reads = [new Error("the read did not answer")];

  const page = await mount();

  expect(page.text()).toContain(FOLDER_AGREEMENT_UNREADABLE);
  expect(page.prompts().length).toBe(0);
});

test("no row asks for an accent control, whatever each row is asking for", async () => {
  reads = [viewOf(lineFor("/media"), settledLineFor("/films", "/data/films"))];

  await mount();

  const buttons = screen.getAllByRole("button");
  expect(buttons.length, "the section offers nothing to press").toBeGreaterThan(1);
  expect(
    buttons.filter(
      (button) => button.dataset.variant !== undefined && button.dataset.variant !== "ghost",
    ),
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
