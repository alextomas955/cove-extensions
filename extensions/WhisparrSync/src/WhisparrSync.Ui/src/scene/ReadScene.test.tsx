// @vitest-environment jsdom
import { afterEach, beforeEach, expect, onTestFinished, test, vi } from "vitest";
import { cleanup, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, neverAnswers, onRoute, resetHost } from "../common/lib/testHost";
import { onCardsChanged } from "../common/lib/cardsChanged";
import { createTestQueryClient } from "../common/lib/testQueryClient";
import type { Sent } from "../common/lib/testRoutes";
import {
  jobStatus,
  permissionDenial,
  setupFailing,
  setupIncomplete,
} from "../common/lib/testAnswers";
import { createSetupQueryClient } from "../common/lib/testSetup";
import * as copy from "../common/ui/copy";
import { STATE_VOCABULARY } from "../common/ui/stateVocabularyLogic";
import { type SceneActionResult } from "../wire";
import * as sceneCopy from "./sceneCopy";
import {
  control,
  view,
  mount,
  answer,
  notices,
  LINK_RESULT,
  RUN_BUDGET,
  values,
  labels,
} from "./testSceneTab";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(() => {
  resetHost();
});

afterEach(() => {
  cleanup();
  vi.useRealTimers();
});

test.each([
  [
    "notAdded",
    "Whisparr does not have this scene. Add it to monitor it or to search for it.",
    ["Add to Whisparr", "Exclude"],
  ],
  [
    "excluded",
    "This scene is on Whisparr's exclusion list. Remove the exclusion to add, monitor or search for it.",
    ["Remove exclusion"],
  ],
] as const)(
  "a %s scene says what that means and draws no fact rows",
  async (state, sentence, buttons) => {
    await mount(view({ state, qualityProfileName: "HD-1080p", coveFileNotInWhisparr: true }));

    expect(screen.getByText(sentence)).toBeTruthy();
    expect(labels()).toEqual([]);
    expect(notices()).toEqual([]);
    expect(screen.getAllByRole("button").map((button) => button.textContent)).toEqual(buttons);
  },
);

test("the scene's page in Whisparr is a link that opens in a new tab", async () => {
  await mount(view({ whisparrUrl: "http://whisparr:6969/movie/41" }));

  const link = screen.getByRole("link", { name: "Open in Whisparr" });
  expect(link.getAttribute("href")).toBe("http://whisparr:6969/movie/41");
  expect(link.getAttribute("target")).toBe("_blank");
  expect(link.getAttribute("rel")).toBe("noreferrer");
});

test("a scene the server names no Whisparr page for draws no link to one", async () => {
  await mount(view({ state: "notAdded", whisparrUrl: null }));

  expect(screen.queryByRole("link", { name: "Open in Whisparr" })).toBeNull();
});

test("a profile read that established nothing keeps the named fact and says so", async () => {
  await mount(view({ qualityName: "WEBDL-1080p", profileReadDidNotComplete: true }));

  expect(notices()).toEqual([["Cove could not read the quality profile from Whisparr", null]]);
  expect(screen.getByRole("button", { name: "Try again" })).toBeTruthy();
  expect(labels()).toEqual([sceneCopy.SCENE_FACT_QUALITY]);
  expect(values()).toEqual(["WEBDL-1080p"]);
});

// A run is followed until it ends, also after the test that started it.
async function endLinkRun(): Promise<void> {
  onRoute("GET", "job-status/job-1", jobStatus("completed", { summary: LINK_RESULT }));
  expect(await screen.findByText(LINK_RESULT, {}, RUN_BUDGET)).toBeTruthy();
}

const LINK_RUNNING = "The job is running. Its result will be in Settings → Operations → Jobs.";

test("a link job that is going is stated, announced, and cannot be started twice", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", jobStatus("running"));
  await mount(view({ coveFileNotInWhisparr: true }));

  await user.click(control("Link my file"));

  const linking = await screen.findByRole("button", {
    name: `Linking your file. ${copy.WAITING_FOR_WHISPARR}`,
  });
  expect(linking.getAttribute("aria-disabled")).toBe("true");
  expect(notices()).toEqual([["Whisparr does not have your file", LINK_RUNNING]]);
  expect(screen.getAllByRole("status").map((line) => line.textContent)).toContain(LINK_RUNNING);

  await user.click(linking);
  expect(callsTo("POST", "scene/1/link-file")).toHaveLength(1);
  await endLinkRun();
});

test("a link job that waits for other jobs says so, and its button keeps its name", async () => {
  const waiting =
    "The job waits for other jobs. Its result will be in Settings → Operations → Jobs.";
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", jobStatus("pending"));
  await mount(view({ coveFileNotInWhisparr: true }));

  await userEvent.setup().click(control("Link my file"));

  const waits = await screen.findByRole("button", {
    name: "Link my file. The job waits for other jobs.",
  });
  expect(waits.getAttribute("aria-disabled")).toBe("true");
  expect(notices()).toEqual([["Whisparr does not have your file", waiting]]);
  expect(screen.getAllByRole("status").map((line) => line.textContent)).toContain(waiting);
  await endLinkRun();
});

test("a link job that failed says why", async () => {
  const reason = "Nothing was changed. Whisparr is not connected.";
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", jobStatus("failed", { error: reason, summary: reason }));
  await mount(view({ coveFileNotInWhisparr: true }));

  await userEvent.setup().click(control("Link my file"));

  expect(await screen.findByText(reason)).toBeTruthy();
});

test("a press that works takes away the failure of the press before it", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/link-file", () => Promise.reject(new Error("nothing answered")));
  onRoute("POST", "scene/1/monitor", answer());
  await mount(view({ state: "unmonitored", coveFileNotInWhisparr: true }));

  await user.click(control("Link my file"));
  expect(await screen.findByText(copy.CHANGE_DID_NOT_FINISH)).toBeTruthy();

  onRoute("GET", "scene/1", view({ coveFileNotInWhisparr: true }));
  await user.click(control(copy.VERB_LABEL.monitor));

  expect(await screen.findByRole("button", { name: copy.VERB_LABEL.unmonitor })).toBeTruthy();
  expect(screen.queryByText(copy.CHANGE_DID_NOT_FINISH)).toBeNull();
});

test("the result of a link job takes the place of what an earlier search said", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", answer({ searchIsWithWhisparr: true }));
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", jobStatus("completed", { summary: LINK_RESULT }));
  await mount(view({ coveFileNotInWhisparr: true }));
  await user.click(control(copy.VERB_LABEL.search));
  expect(await screen.findByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeTruthy();

  await user.click(control("Link my file"));

  expect(await screen.findByText(LINK_RESULT)).toBeTruthy();
  expect(screen.queryByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeNull();
});

test("a verb holds every control until it is answered, then the scene is read back", async () => {
  const user = userEvent.setup();
  const settled = Promise.withResolvers<Sent<SceneActionResult>>();
  onRoute("POST", "scene/1/search", () => settled.promise);
  const changed: number[][] = [];
  onTestFinished(onCardsChanged((_kind, coveIds) => changed.push([...coveIds])));
  await mount(view({ state: "unmonitored", coveFileNotInWhisparr: true }));

  await user.click(control(copy.VERB_LABEL.search));

  const held = screen.getAllByRole<HTMLButtonElement>("button");
  expect(held.map((one) => one.textContent)).toEqual([
    "Link my file",
    "Monitor",
    "Search",
    "Exclude",
  ]);
  expect(held.every((one) => one.getAttribute("aria-disabled") === "true")).toBe(true);
  expect(
    held.every((one) => one.getAttribute("aria-label")?.endsWith(copy.WAITING_FOR_WHISPARR)),
  ).toBe(true);
  expect(
    screen
      .getAllByText(copy.WAITING_FOR_WHISPARR)
      .filter((line) => line.closest("button") === null),
  ).toHaveLength(1);

  settled.resolve(answer());

  await waitFor(() => {
    expect(callsTo("GET", "scene/1")).toHaveLength(2);
  });
  expect(control(copy.VERB_LABEL.search).getAttribute("aria-disabled")).toBeNull();
  expect(changed).toEqual([[1]]);
});

test.each([
  ["a refusal", () => answer({ refusal: "instanceRefused" }), copy.WHISPARR_REFUSED_THE_READ],
  [
    "no answer at all",
    () => Promise.reject(new Error("nothing answered")),
    "Cove could not finish the change. Try again.",
  ],
])("a verb met with %s states that beneath the controls", async (_named, reply, sentence) => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/exclude", reply);
  await mount(view({ state: "unmonitored" }));

  await user.click(control(copy.VERB_LABEL.exclude));

  expect((await screen.findByText(sentence)).closest("[role='status']")).not.toBeNull();
  expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull();
});

test.each([
  ["Add to Whisparr", "add", "notAdded", "unmonitored"],
  ["Monitor", "monitor", "unmonitored", "monitored"],
  ["Unmonitor", "unmonitor", "monitored", "unmonitored"],
  ["Exclude", "exclude", "unmonitored", "excluded"],
  ["Remove exclusion", "remove-exclusion", "excluded", "notAdded"],
] as const)(
  "%s with no answer states no failure once the scene is in the state it asked for",
  async (name, route, before, after) => {
    const user = userEvent.setup();
    onRoute("POST", `scene/1/${route}`, () => answer({ refusal: "didNotReachWhisparr" }));
    await mount(view({ state: before }));

    await user.click(control(name));
    expect(await screen.findByText(copy.CHANGE_DID_NOT_FINISH)).toBeTruthy();

    onRoute("GET", "scene/1", view({ state: after }));
    onRoute("POST", `scene/1/${route}`, () => Promise.reject(new Error("nothing answered")));
    await user.click(control(name));

    expect(await screen.findByText(STATE_VOCABULARY[after].label)).toBeTruthy();
    expect(screen.queryByText(copy.CHANGE_DID_NOT_FINISH)).toBeNull();
  },
);

test.each([
  [true, ["/settings/whisparr-sync"]],
  [false, []],
])(
  "a refused add links the settings path only for an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    const user = userEvent.setup();
    onRoute("POST", "scene/1/add", answer({ refusal: "noAgreedRootForThisEntity" }));
    await mount(
      view({ state: "notAdded" }),
      createSetupQueryClient(undefined, { canChangeWhisparr: true, canOpenSettings }),
    );

    await user.click(control(sceneCopy.SCENE_ADD));

    const sentence =
      'Cove does not know this folder\'s path in Whisparr. Enter it under "Library paths" in Settings → Extensions → Whisparr Sync.';
    expect(
      await screen.findByText(
        (_, element) =>
          element?.getAttribute("role") === "status" && element.textContent === sentence,
      ),
    ).toBeDefined();
    expect(
      screen
        .queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" })
        .map((link) => link.getAttribute("href")),
    ).toEqual(links);
  },
);

test("a confirmed search is stated only until the next verb starts", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", answer({ searchIsWithWhisparr: true }));
  onRoute("POST", "scene/1/exclude", neverAnswers);
  await mount(view({ state: "unmonitored" }));

  await user.click(control(copy.VERB_LABEL.search));
  expect(await screen.findByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeTruthy();

  await waitFor(() => {
    expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull();
  });
  await user.click(control(copy.VERB_LABEL.exclude));

  expect(screen.queryByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeNull();
});

const SETUP_NOT_FINISHED = [
  "Whisparr Sync setup is not finished",
  "The File renaming check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
];

test("a setup still being checked holds the controls and is not drawn as a problem", async () => {
  onRoute("GET", "setup", neverAnswers);
  await mount(view(), createTestQueryClient());

  expect(notices()).toEqual([]);
  expect(screen.getByText("Checking the Whisparr Sync setup")).toBeTruthy();
  expect(screen.queryByText(/Exclude also unmonitors it/)).toBeNull();
  const buttons = screen.getAllByRole("button");
  expect(buttons.map((button) => button.textContent)).toEqual(["Unmonitor", "Search", "Exclude"]);
  for (const button of buttons) {
    expect(button.getAttribute("aria-disabled"), button.textContent).toBe("true");
  }
});

test("a failed setup check makes every control unavailable and states its reason once", async () => {
  const user = userEvent.setup();
  const failing = setupFailing({
    kind: "renaming",
    subject: null,
    reason: "renameFoldersOn",
    agreement: null,
  });
  await mount(view({ state: "notAdded" }), createSetupQueryClient(failing));

  const reason =
    "Whisparr Sync setup is not finished. The File renaming check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";
  const buttons = screen.getAllByRole<HTMLButtonElement>("button");
  expect(buttons.map((button) => button.getAttribute("aria-label"))).toEqual([
    `Add to Whisparr. ${reason}`,
    `Exclude. ${reason}`,
  ]);
  for (const button of buttons) {
    expect(button.getAttribute("aria-disabled"), button.textContent).toBe("true");
  }
  expect(notices()).toEqual([SETUP_NOT_FINISHED]);

  await user.click(buttons[0]);
  expect(callsTo("POST", "scene/1/add")).toEqual([]);
});

test.each([
  [true, 1],
  [false, 0],
])(
  "a failed setup check links the settings path only for an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    const failing = setupFailing({
      kind: "renaming",
      subject: null,
      reason: "renameFoldersOn",
      agreement: null,
    });
    await mount(
      view({ state: "notAdded" }),
      createSetupQueryClient(failing, { canChangeWhisparr: true, canOpenSettings }),
    );

    expect(notices()).toEqual([SETUP_NOT_FINISHED]);
    expect(
      screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
    ).toHaveLength(links);
  },
);

// The setup was ready when the tab read it and a check failed before the press reached the server.
test("a press refused for the setup reads it again and states the failed check, not a retry", async () => {
  const user = userEvent.setup();
  const failing = setupFailing({
    kind: "renaming",
    subject: null,
    reason: "renameFoldersOn",
    agreement: null,
  });
  onRoute("GET", "setup", failing);
  onRoute("POST", "scene/1/exclude", errorAnswer(409, setupIncomplete("File renaming")));
  await mount(view({ state: "unmonitored" }));

  await user.click(control(copy.VERB_LABEL.exclude));

  await screen.findByRole("region");
  expect(notices()).toEqual([SETUP_NOT_FINISHED]);
  expect(screen.queryByText(copy.CHANGE_DID_NOT_FINISH)).toBeNull();
  for (const button of screen.getAllByRole<HTMLButtonElement>("button")) {
    expect(button.getAttribute("aria-disabled"), button.textContent).toBe("true");
  }
});

const NEEDS_CONFIGURE =
  "Your Cove account cannot change Whisparr. It needs permission to configure extensions.";

test.each(["notAdded", "unmonitored", "monitored", "excluded"] as const)(
  "an account that cannot configure extensions gets the reason in place of the buttons of a %s scene",
  async (state) => {
    await mount(
      view({ state, coveFileNotInWhisparr: true }),
      createSetupQueryClient(undefined, { canChangeWhisparr: false, canOpenSettings: false }),
    );

    expect(screen.getByText(NEEDS_CONFIGURE)).toBeTruthy();
    expect(screen.queryAllByRole("button")).toEqual([]);
    expect(notices()).toEqual([]);
  },
);

test("a press refused for want of a permission names it, not a retry", async () => {
  const user = userEvent.setup();
  onRoute("GET", "access", { canChangeWhisparr: false, canOpenSettings: false });
  onRoute("POST", "scene/1/exclude", errorAnswer(403, permissionDenial("extensions.configure")));
  await mount(view({ state: "unmonitored" }));

  await user.click(control(copy.VERB_LABEL.exclude));

  expect(await screen.findByText(NEEDS_CONFIGURE)).toBeTruthy();
  expect(screen.queryByText(copy.CHANGE_DID_NOT_FINISH)).toBeNull();
  expect(screen.queryAllByRole("button")).toEqual([]);
});

test("Exclude on a monitored scene says that it unmonitors it, and moves focus to the new state", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/exclude", answer());
  await mount(view({ coveFileNotInWhisparr: true }));
  expect(
    screen.getByText("Search can download this scene again. Exclude also unmonitors it."),
  ).toBeTruthy();

  onRoute("GET", "scene/1", view({ state: "excluded" }));
  await user.click(control("Exclude"));

  expect(await screen.findByRole("button", { name: "Remove exclusion" })).toBeTruthy();
  expect(document.activeElement).toBe(screen.getByRole("group", { name: "Whisparr, Excluded" }));
});

test("the download caption stays under a search that failed", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", () => Promise.reject(new Error("nothing answered")));
  await mount(view({ coveFileNotInWhisparr: true }));
  const caption = "Search can download this scene again. Exclude also unmonitors it.";
  expect(screen.getByText(caption)).toBeTruthy();

  await user.click(control("Search"));

  expect(await screen.findByText(copy.CHANGE_DID_NOT_FINISH)).toBeTruthy();
  expect(screen.getByText(caption)).toBeTruthy();
});

test("the line that says a search started takes the place of the download caption, not of the one on Exclude", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", answer({ searchIsWithWhisparr: true }));
  await mount(view());

  onRoute("GET", "scene/1", view({ download: { stage: "downloading", percent: 45 } }));
  await user.click(control("Search"));

  expect(await screen.findByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeTruthy();
  expect(await screen.findByRole("progressbar")).toBeTruthy();
  expect(screen.getByText("Exclude also unmonitors it.")).toBeTruthy();
});
