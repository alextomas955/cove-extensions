/** The scene tab of one video over a host that answers its routes, and what a reader finds on it. */
import { render, screen } from "@testing-library/react";

import { onRoute } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import type { Sent } from "../common/lib/testRoutes";
import { sceneDetail } from "../common/lib/testAnswers";
import { createSetupQueryClient } from "../common/lib/testSetup";
import { STATE_VOCABULARY } from "../common/ui/stateVocabularyLogic";
import { type SceneActionResult, type SceneDetailView } from "../wire";
import { WhisparrSceneTab } from "./WhisparrSceneTab";

export function view(overrides: Partial<Sent<SceneDetailView>> = {}): Sent<SceneDetailView> {
  return sceneDetail({ state: "monitored", ...overrides });
}

export function answer(overrides: Partial<Sent<SceneActionResult>> = {}): Sent<SceneActionResult> {
  return {
    refusal: "none",
    searchIsWithWhisparr: false,
    goneQualityProfile: null,
    libraryPath: null,
    ...overrides,
  };
}

export async function mount(
  answered: Sent<SceneDetailView>,
  setup = createSetupQueryClient(),
): Promise<void> {
  onRoute("GET", "scene/1", answered);
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, setup));
  await screen.findByText(STATE_VOCABULARY[answered.state].label);
}

export const SCENE_NOT_READ = "Cove could not read this scene from Whisparr";

export const NOT_REACHED = "Cove could not reach Whisparr";

/** One notice's box as a reader hears it: its heading, then its text. */
export const notices = () =>
  screen
    .queryAllByRole("region")
    .map((box) => [
      box.querySelector("h4")?.textContent,
      box.querySelector("p")?.textContent ?? null,
    ]);

export const labels = () => screen.queryAllByRole("term").map((label) => label.textContent);

export const values = () => screen.queryAllByRole("definition").map((value) => value.textContent);

export function control(name: string): HTMLButtonElement {
  return screen.getByRole<HTMLButtonElement>("button", { name });
}

export const FILE_WARNING =
  "Whisparr downloads this scene again when your indexers offer it. Link your file to stop that.";

export const LINK_RESULT =
  "1 given a folder of their own, 1 linked, 1 recorded by Whisparr, 0 refused.";

// The status of a run that goes on is read again after a wait that grows.
export const RUN_BUDGET = { timeout: 3000 };
