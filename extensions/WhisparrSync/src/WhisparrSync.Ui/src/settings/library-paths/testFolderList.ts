/** The library folders as a list, over a host that answers for them. */
import { expect } from "vitest";
import { createElement } from "react";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, hostCalls, onRoute } from "../../common/lib/testHost";
import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import type {
  FolderAgreementRootLine,
  FolderAgreementView,
  FolderMappingSaveResult,
} from "../../wire";
import {
  FOLDER_AGREEMENT_PATH,
  FOLDER_AGREEMENT_SAVE,
  FOLDER_AGREEMENT_WITHDRAW,
} from "./libraryPathsCopy";
import { FolderList } from "./FolderAgreementSection";
import { useFolderAgreement } from "./useFolderAgreement";

function Section() {
  const folders = useFolderAgreement();
  return createElement(FolderList, {
    folders,
    lines: folders.view?.roots ?? [],
    asked: [],
    checkAgainOffered: true,
  });
}

export const MAPPINGS = "addressing/folder-mappings";

// Taken in order, so a re-read can answer differently from the first read.
export function answerReads(...answers: (FolderAgreementView | Error)[]): void {
  onRoute("GET", MAPPINGS, () => {
    const answer = answers.shift();
    if (answer === undefined) return Promise.reject(new Error("no read arranged"));
    return answer instanceof Error ? Promise.reject(answer) : answer;
  });
}

export function answerSaves(
  answers: Partial<Record<string, FolderMappingSaveResult | Promise<FolderMappingSaveResult>>>,
): void {
  onRoute("PUT", MAPPINGS, (call) => {
    const root = (call.body as { coveRoot: string }).coveRoot;
    const answer = answers[root];
    if (answer === undefined) return Promise.reject(new Error(`no save arranged for ${root}`));
    return answer;
  });
}

export function lineFor(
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

export function settledLineFor(root: string, mapping: string): FolderAgreementRootLine {
  return { root, state: "found", instancePath: mapping, refusal: null, pathsTried: [], mapping };
}

export function lineWithNoVideoFor(root: string, mapping: string | null): FolderAgreementRootLine {
  return {
    root,
    state: "needsScannedVideo",
    instancePath: null,
    refusal: "noFileToProbeWith",
    pathsTried: [],
    mapping,
  };
}

export function viewOf(...roots: FolderAgreementRootLine[]): FolderAgreementView {
  return { roots };
}

export async function mount() {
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

export async function typeInto(
  page: Awaited<ReturnType<typeof mount>>,
  root: string,
  value: string,
) {
  const input = page.inputFor(root);
  if (input === null) throw new Error(`No path field found under ${root}`);
  await page.user.type(input, value);
}

export async function press(user: ReturnType<typeof userEvent.setup>, button: HTMLElement | null) {
  if (button === null) throw new Error("No control found to press");
  await user.click(button);
}

export const puts = () => hostCalls.filter((call) => call.method === "PUT");
