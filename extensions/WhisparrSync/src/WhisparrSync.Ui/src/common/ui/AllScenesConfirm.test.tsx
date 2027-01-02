// @vitest-environment jsdom
import { expect, test, vi } from "vitest";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, neverAnswers, onRoute } from "../lib/testHost";
import type { MetadataSource, SceneCountView, WhisparrEntityKind } from "../../wire";
import { AllScenesConfirm } from "./AllScenesConfirm";

const IDS = Array.from({ length: 12 }, (_, index) => index + 1);

function ask(
  kind: WhisparrEntityKind,
  entityIds: readonly number[],
  source: MetadataSource | null = "stashDb",
  downloadsPaused = false,
) {
  const onConfirm = vi.fn<() => void>();
  const onCancel = vi.fn<() => void>();
  const { unmount } = render(
    <AllScenesConfirm
      kind={kind}
      entityIds={entityIds}
      source={source}
      downloadsPaused={downloadsPaused}
      onConfirm={onConfirm}
      onCancel={onCancel}
    />,
  );
  return { onConfirm, onCancel, unmount };
}

const DOWNLOADS =
  "Whisparr downloads every scene you are missing, when your indexers have it. Switching to Monitor new releases later does not stop this.";

const question = () => screen.getByRole("dialog", { name: "Monitor all scenes" });

test.each([
  [
    "a studio",
    "studio",
    [7],
    { scenes: 1665, notCounted: 0, source: "stashDb" },
    "StashDB lists 1,665 scenes for this studio.",
  ],
  [
    "a performer",
    "performer",
    [7],
    { scenes: 342, notCounted: 0, source: "stashDb" },
    "StashDB lists 342 scenes with this performer.",
  ],
  [
    "a selection",
    "studio",
    IDS,
    { scenes: 8214, notCounted: 0, source: "stashDb" },
    "StashDB lists 8,214 scenes for 12 studios.",
  ],
  [
    "a selection with two that have no number",
    "studio",
    IDS,
    { scenes: 8214, notCounted: 2, source: "stashDb" },
    "StashDB lists 8,214 scenes for 10 studios. Cove could not count the other 2.",
  ],
  [
    "a selection with one that has no number",
    "performer",
    [7, 8],
    { scenes: 1, notCounted: 1, source: "thePornDb" },
    "ThePornDB lists 1 scene for 1 performer. Cove could not count the other one.",
  ],
  // ThePornDB counts a scene of two of the performers twice.
  [
    "performers on ThePornDB",
    "performer",
    [7, 8, 9],
    { scenes: 900, notCounted: 0, source: "thePornDb" },
    "ThePornDB lists up to 900 scenes for 3 performers.",
  ],
  [
    "a source that gave no number",
    "studio",
    [7],
    { scenes: null, notCounted: 1, source: "stashDb" },
    "There can be thousands of scenes. Cove could not count them.",
  ],
] satisfies [string, WhisparrEntityKind, number[], SceneCountView, string][])(
  "the number starts the question for %s",
  async (_, kind, ids, answer, sentence) => {
    onRoute("POST", `entity/${kind}/scene-count`, answer);
    ask(kind, ids);

    await within(question()).findByText(`${sentence} ${DOWNLOADS}`);

    expect(callsTo("POST", `entity/${kind}/scene-count`).map((call) => call.body)).toEqual([
      { entityIds: ids },
    ]);
  },
);

test("while downloads are paused, the question says in a paragraph of its own that the scenes wait", () => {
  onRoute("POST", "entity/studio/scene-count", neverAnswers);
  ask("studio", [7], "stashDb", true);

  expect(question().textContent).toContain(
    `${DOWNLOADS}\n\nDownloads are paused in Whisparr. These scenes wait until downloads resume.`,
  );
});

test("a count that Cove could not make says so", async () => {
  onRoute("POST", "entity/studio/scene-count", errorAnswer(500));
  ask("studio", [7]);

  expect(
    await within(question()).findByText(
      `There can be thousands of scenes. Cove could not count them. ${DOWNLOADS}`,
    ),
  ).toBeTruthy();
});

test.each([
  ["stashDb", "StashDB"],
  [null, "the metadata source"],
] satisfies [MetadataSource | null, string][])(
  "the question can be answered while Cove counts on %s, and then the count is given up",
  async (source, name) => {
    const user = userEvent.setup();
    onRoute("POST", "entity/studio/scene-count", neverAnswers);
    const { onConfirm, onCancel, unmount } = ask("studio", [7], source);

    expect(
      within(question()).getByText(
        `There can be thousands of scenes, and Cove is counting them on ${name}. ${DOWNLOADS}`,
      ),
    ).toBeTruthy();
    await user.click(within(question()).getByRole("button", { name: "Monitor all scenes" }));
    expect(onConfirm).toHaveBeenCalledOnce();
    expect(onCancel).not.toHaveBeenCalled();

    const [{ signal }] = callsTo("POST", "entity/studio/scene-count");
    expect(signal?.aborted).toBe(false);
    unmount();
    expect(signal?.aborted).toBe(true);
  },
);
