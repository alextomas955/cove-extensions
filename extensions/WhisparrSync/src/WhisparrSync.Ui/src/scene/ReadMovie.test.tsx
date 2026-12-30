// @vitest-environment jsdom
import { expect, test } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import {
  FULL_ACCESS,
  refusal,
  sceneActionResult,
  sceneDownload,
  setupFailing,
} from "../common/lib/testAnswers";
import { callsTo, onRoute } from "../common/lib/testHost";
import { answerSetupReadAgain, createSetupQueryClient } from "../common/lib/testSetup";
import type { SceneDetailView } from "../wire";
import { control, labels, mount, NOT_REACHED, notices, values, view } from "./testSceneTab";
import { WhisparrSceneTab } from "./WhisparrSceneTab";

const MANAGED = "Movies are managed in Whisparr.";
const GONE = "Whisparr no longer has this movie. You can add it again in Whisparr.";
const IS_A_MOVIE = "This video is a movie. Reload the page.";
const PAGE = "http://whisparr:6969/movie/tmdb%3A4711";

const movie = (overrides: Partial<SceneDetailView> = {}) =>
  view({ itemType: "movie", ...overrides });

const whisparrLink = () => screen.queryByRole("link", { name: "Open in Whisparr" });

test.each([
  ["monitored", "Whisparr, Monitored"],
  ["unmonitored", "Whisparr, Unmonitored"],
] as const)(
  "a %s movie shows its type and quality, and nothing to press",
  async (state, heading) => {
    await mount(movie({ state, qualityName: "WEBDL-1080p", whisparrUrl: PAGE }));

    expect(screen.getByRole("group", { name: heading })).toBeTruthy();
    expect(labels()).toEqual(["Type", "File quality"]);
    expect(values()).toEqual(["Movie", "WEBDL-1080p"]);
    expect(screen.getByText(MANAGED)).toBeTruthy();
    expect(whisparrLink()?.getAttribute("href")).toBe(PAGE);
    expect(notices()).toEqual([]);
    expect(screen.queryAllByRole("button")).toEqual([]);
  },
);

test("a movie without a file in Whisparr shows no quality", async () => {
  await mount(movie({ whisparrUrl: PAGE }));

  expect(labels()).toEqual(["Type"]);
  expect(screen.getByText(MANAGED)).toBeTruthy();
});

test("a movie whose download runs has no way to remove it", async () => {
  await mount(movie({ state: "monitored", downloads: [sceneDownload()] }));

  expect(screen.getByText(MANAGED)).toBeTruthy();
  expect(screen.queryAllByRole("button")).toEqual([]);
});

test("a movie that is no longer in Whisparr says so, with no link and nothing to press", async () => {
  await mount(movie({ state: "notAdded" }));

  expect(screen.getByRole("group", { name: "Whisparr, Not added" })).toBeTruthy();
  expect(values()).toEqual(["Movie"]);
  expect(screen.getByText(GONE)).toBeTruthy();
  expect(screen.queryByText(MANAGED)).toBeNull();
  expect(whisparrLink()).toBeNull();
  expect(screen.queryAllByRole("button")).toEqual([]);
});

test("a movie is still named as one when Whisparr does not answer, below the notice", async () => {
  answerSetupReadAgain();
  await mount(movie({ refusal: "didNotReachWhisparr", state: "statusUnknown" }));

  expect(notices()).toEqual([[NOT_REACHED, "Check that Whisparr is running."]]);
  expect(values()).toEqual(["Movie"]);
  expect(screen.queryByText(MANAGED)).toBeNull();
  const notice = screen.getByRole("region");
  expect(
    notice.compareDocumentPosition(screen.getByText("Type")) & Node.DOCUMENT_POSITION_FOLLOWING,
  ).toBeTruthy();
  expect(screen.getAllByRole("button").map((button) => button.textContent)).toEqual(["Try again"]);

  onRoute("GET", "scene/1", movie());
  await userEvent.setup().click(control("Try again"));

  expect(await screen.findByText(MANAGED)).toBeTruthy();
  expect(notices()).toEqual([]);
});

test.each([
  [
    "with no connection",
    "notConfigured",
    undefined,
    ["Whisparr is not connected", "Connect it in Settings → Extensions → Whisparr Sync."],
  ],
  [
    "with a Whisparr that is too old",
    "notConfigured",
    setupFailing({ kind: "connection", reason: "versionTooOld" }),
    ["Whisparr is too old for Whisparr Sync", "Update Whisparr to the latest version."],
  ],
  [
    "with a refused API key",
    "didNotReachWhisparr",
    setupFailing({ kind: "connection", reason: "keyRejected" }),
    [
      "Whisparr refused the API key",
      "Copy the key from Whisparr's Settings → General into Settings → Extensions → Whisparr Sync.",
    ],
  ],
] as const)("a movie %s says why and is still a movie", async (_, kind, setup, notice) => {
  await mount(movie({ refusal: kind, state: "statusUnknown" }), createSetupQueryClient(setup));

  expect(notices()).toEqual([notice]);
  expect(values()).toEqual(["Movie"]);
  expect(screen.queryAllByRole("button")).toEqual([]);
});

// Setup and permission matter only for an action, and a movie has none.
test("a movie names neither a setup that is not finished nor a permission that is missing", async () => {
  const setup = createSetupQueryClient(
    setupFailing({ kind: "rootFolders", reason: "noRootFolders" }),
    {
      ...FULL_ACCESS,
      canChangeWhisparr: false,
    },
  );
  await mount(movie(), setup);

  expect(notices()).toEqual([]);
  expect(screen.queryByText(/permission/)).toBeNull();
});

// The kept video of a merge can become a movie while its tab is open.
test("a press on a video that became a movie leaves the movie on the tab", async () => {
  onRoute("POST", "scene/1/monitor", sceneActionResult({ refusal: refusal("videoIsMovie") }));
  await mount(view({ state: "unmonitored" }));

  onRoute("GET", "scene/1", movie({ state: "unmonitored" }));
  await userEvent.setup().click(control("Monitor"));

  expect(await screen.findByText(MANAGED)).toBeTruthy();
  expect(callsTo("POST", "scene/1/monitor")).toHaveLength(1);
  expect(screen.queryAllByRole("button")).toEqual([]);
});

test("a press on a video that became a movie says so where the tab could not be read again", async () => {
  onRoute("POST", "scene/1/monitor", sceneActionResult({ refusal: refusal("videoIsMovie") }));
  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient()));
  const monitor = await screen.findByRole("button", { name: "Monitor" });

  onRoute("GET", "scene/1", () => Promise.reject(new Error("nothing answered")));
  await userEvent.setup().click(monitor);

  await waitFor(() => expect(screen.getByText(IS_A_MOVIE)).toBeTruthy());
});
