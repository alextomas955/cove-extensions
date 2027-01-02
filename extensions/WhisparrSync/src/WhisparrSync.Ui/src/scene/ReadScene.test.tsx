// @vitest-environment jsdom
import { expect, onTestFinished, test } from "vitest";
import { cleanup, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, neverAnswers, onRoute } from "../common/lib/testHost";
import { onCardsChanged } from "../common/lib/cardsChanged";
import { createTestQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import {
  FULL_ACCESS,
  jobStatus,
  permissionDenial,
  refusal,
  removalResult,
  sceneActionResult,
  sceneDownload,
  setupFailing,
  setupIncomplete,
} from "../common/lib/testAnswers";
import { createSetupQueryClient } from "../common/lib/testSetup";
import * as copy from "../common/ui/copy";
import type { DownloadRemovalResult, SceneActionResult } from "../wire";
import * as sceneCopy from "./sceneCopy";
import {
  control,
  view,
  mount,
  notices,
  LINK_RESULT,
  RUN_BUDGET,
  values,
  labels,
} from "./testSceneTab";

test.each([
  [
    "notAdded",
    "Add this scene to monitor or search for it. Adding it does not download anything.",
    ["Add to Whisparr", "Exclude"],
  ],
  [
    "excluded",
    "Remove the exclusion to add, monitor or search for this scene.",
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

// A run is still followed after the test that started it.
async function endLinkRun(): Promise<void> {
  onRoute("GET", "/api/jobs/job-1", jobStatus("completed", { summary: LINK_RESULT }));
  expect(await screen.findByText(LINK_RESULT, {}, RUN_BUDGET)).toBeTruthy();
}

const LINK_RUNNING = "The job is running. Its result will be in Settings → Operations → Jobs.";

test("a link job that is going is stated, announced, and cannot be started twice", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "/api/jobs/job-1", jobStatus("running"));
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
  const waiting = "Waiting for other jobs. The result will be in Settings → Operations → Jobs.";
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "/api/jobs/job-1", jobStatus("pending"));
  await mount(view({ coveFileNotInWhisparr: true }));

  await userEvent.setup().click(control("Link my file"));

  const waits = await screen.findByRole("button", {
    name: "Link my file. Waiting for other jobs.",
  });
  expect(waits.getAttribute("aria-disabled")).toBe("true");
  expect(notices()).toEqual([["Whisparr does not have your file", waiting]]);
  expect(screen.getAllByRole("status").map((line) => line.textContent)).toContain(waiting);
  await endLinkRun();
});

test("a link job that failed says why", async () => {
  const reason = "Nothing was changed. Whisparr is not connected.";
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "/api/jobs/job-1", jobStatus("failed", { error: reason, summary: reason }));
  await mount(view({ coveFileNotInWhisparr: true }));

  await userEvent.setup().click(control("Link my file"));

  expect(await screen.findByText(reason)).toBeTruthy();
});

test("a press that works takes away the failure of the press before it", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/link-file", () => Promise.reject(new Error("nothing answered")));
  onRoute("POST", "scene/1/monitor", sceneActionResult());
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
  onRoute("POST", "scene/1/search", sceneActionResult());
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "/api/jobs/job-1", jobStatus("completed", { summary: LINK_RESULT }));
  await mount(view({ coveFileNotInWhisparr: true }));
  await user.click(control(copy.VERB_LABEL.search));
  expect(await screen.findByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeTruthy();

  await user.click(control("Link my file"));

  expect(await screen.findByText(LINK_RESULT)).toBeTruthy();
  expect(screen.queryByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeNull();
});

test("a verb holds every control until it is answered, then the scene is read back", async () => {
  const user = userEvent.setup();
  const settled = Promise.withResolvers<SceneActionResult>();
  onRoute("POST", "scene/1/search", () => settled.promise);
  const changed: unknown[] = [];
  onTestFinished(onCardsChanged((_kind, coveIds) => changed.push(coveIds)));
  await mount(view({ state: "unmonitored", coveFileNotInWhisparr: true }));

  await user.click(control(copy.VERB_LABEL.search));

  const held = screen.getAllByRole<HTMLButtonElement>("button");
  expect(held.map((one) => one.textContent)).toEqual([
    "Link my file",
    "Monitor",
    "Search",
    "Choose a release",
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

  settled.resolve(sceneActionResult());

  await waitFor(() => expect(callsTo("GET", "scene/1")).toHaveLength(2));
  expect(control(copy.VERB_LABEL.search).getAttribute("aria-disabled")).toBeNull();
  expect(changed).toEqual([[1]]);
});

test("a refused verb is stated beneath the controls, which can be pressed again", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/exclude", sceneActionResult({ refusal: refusal("instanceRefused") }));
  await mount(view({ state: "unmonitored" }));

  await user.click(control(copy.VERB_LABEL.exclude));

  const line = await screen.findByText(copy.WHISPARR_REFUSED_THE_READ);
  expect(line.closest("[role='status']")).not.toBeNull();
  expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull();
});

test("Monitor with no answer states no failure once the scene is in the state it asked for", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/monitor", () => Promise.reject(new Error("nothing answered")));
  await mount(view({ state: "unmonitored" }));

  await user.click(control("Monitor"));
  expect(await screen.findByText(copy.CHANGE_DID_NOT_FINISH)).toBeTruthy();

  onRoute("GET", "scene/1", view());
  await user.click(control("Monitor"));

  expect(await screen.findByText(copy.STATE_MONITORED)).toBeTruthy();
  expect(screen.queryByText(copy.CHANGE_DID_NOT_FINISH)).toBeNull();
});

test("a search is stated only until the next verb starts", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", sceneActionResult());
  onRoute("POST", "scene/1/exclude", neverAnswers);
  await mount(view({ state: "unmonitored" }));

  await user.click(control(copy.VERB_LABEL.search));
  expect(await screen.findByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeTruthy();

  await waitFor(() =>
    expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull(),
  );
  await user.click(control(copy.VERB_LABEL.exclude));

  expect(screen.queryByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeNull();
});

const EXCLUDE_UNMONITORS = "Also unmonitors the scene.";

const SETUP_NOT_FINISHED = [
  "Whisparr Sync setup is not finished",
  "Fix the File renaming check in Settings → Extensions → Whisparr Sync.",
];

test("a setup still being checked holds the controls and is not drawn as a problem", async () => {
  onRoute("GET", "setup", neverAnswers);
  await mount(view(), createTestQueryClient());

  expect(notices()).toEqual([]);
  expect(screen.getByText("Checking the Whisparr Sync setup")).toBeTruthy();
  expect(screen.queryByText(EXCLUDE_UNMONITORS)).toBeNull();
  const buttons = screen.getAllByRole("button");
  expect(buttons.map((button) => button.textContent)).toEqual([
    "Unmonitor",
    "Search",
    "Choose a release",
    "Exclude",
  ]);
  for (const button of buttons) {
    expect(button.getAttribute("aria-disabled"), button.textContent).toBe("true");
  }
});

test("a failed setup check makes every control unavailable and states its reason once", async () => {
  const user = userEvent.setup();
  const failing = setupFailing({ kind: "renaming", reason: "renameFoldersOn" });
  await mount(view({ state: "notAdded" }), createSetupQueryClient(failing));

  const reason =
    "Whisparr Sync setup is not finished. Fix the File renaming check in Settings → Extensions → Whisparr Sync.";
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
    const failing = setupFailing({ kind: "renaming", reason: "renameFoldersOn" });
    await mount(
      view({ state: "notAdded" }),
      createSetupQueryClient(failing, {
        canChangeWhisparr: true,
        canConfigure: true,
        canOpenSettings,
        canEditVideos: true,
      }),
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
  const failing = setupFailing({ kind: "renaming", reason: "renameFoldersOn" });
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

const NEEDS_USE = "To make changes in Whisparr, you need permission to use Whisparr Sync.";

test.each(["notAdded", "unmonitored", "monitored", "excluded"] as const)(
  "an account that cannot use Whisparr Sync gets the reason in place of the buttons of a %s scene",
  async (state) => {
    await mount(
      view({ state, coveFileNotInWhisparr: true }),
      createSetupQueryClient(undefined, {
        canChangeWhisparr: false,
        canConfigure: false,
        canOpenSettings: false,
        canEditVideos: false,
      }),
    );

    expect(screen.getByText(NEEDS_USE)).toBeTruthy();
    expect(screen.queryAllByRole("button")).toEqual([]);
    expect(notices()).toEqual([]);
  },
);

test("Exclude on a monitored scene says that it unmonitors it, and moves focus to the new state", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/exclude", sceneActionResult());
  await mount(view({ coveFileNotInWhisparr: true }));
  expect(
    screen.getByText(
      "Search can download this scene again. Choose a release lets you pick the download yourself.",
    ),
  ).toBeTruthy();
  const footer = screen.getByText(EXCLUDE_UNMONITORS).parentElement!;
  expect(within(footer).getByRole("button", { name: "Exclude" })).toBeTruthy();

  onRoute("GET", "scene/1", view({ state: "excluded" }));
  await user.click(control("Exclude"));

  expect(await screen.findByRole("button", { name: "Remove exclusion" })).toBeTruthy();
  expect(document.activeElement).toBe(screen.getByRole("group", { name: "Whisparr, Excluded" }));
});

test("the download caption stays under a search that failed", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", () => Promise.reject(new Error("nothing answered")));
  await mount(view({ coveFileNotInWhisparr: true }));
  const caption =
    "Search can download this scene again. Choose a release lets you pick the download yourself.";
  expect(screen.getByText(caption)).toBeTruthy();

  await user.click(control("Search"));

  expect(await screen.findByText(copy.CHANGE_DID_NOT_FINISH)).toBeTruthy();
  expect(screen.getByText(caption)).toBeTruthy();
});

test("the line that says a search started takes the place of the download caption only", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", sceneActionResult());
  await mount(view());
  expect(
    screen.getByText(
      "Search can download this scene. Choose a release lets you pick the download yourself.",
    ),
  ).toBeTruthy();

  await user.click(control("Search"));

  expect(await screen.findByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeTruthy();
  expect(screen.getByText("Choose a release lets you pick the download yourself.")).toBeTruthy();
  expect(screen.getByText(EXCLUDE_UNMONITORS)).toBeTruthy();
});

test.each([
  [
    { canOpenSettings: true, canConfigure: true },
    "Downloads are paused, so nothing was searched. Resume them in Settings → Extensions → Whisparr Sync.",
    1,
  ],
  [
    { canOpenSettings: false, canConfigure: true },
    "Downloads are paused, so nothing was searched. Ask someone who can change the Whisparr Sync settings to resume them.",
    0,
  ],
  [
    { canOpenSettings: true, canConfigure: false },
    "Downloads are paused, so nothing was searched. Ask someone who can change the Whisparr Sync settings to resume them.",
    0,
  ],
])(
  "a search while downloads are paused says who can resume them (%o)",
  async (access, sentence, links) => {
    const user = userEvent.setup();
    onRoute("POST", "scene/1/search", sceneActionResult({ refusal: refusal("downloadsPaused") }));
    await mount(
      view({ state: "monitored" }),
      createSetupQueryClient(undefined, { ...FULL_ACCESS, ...access }),
    );

    await user.click(control(copy.VERB_LABEL.search));

    await waitFor(() =>
      expect(screen.getAllByRole("status").map((region) => region.textContent)).toContain(sentence),
    );
    expect(
      screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
    ).toHaveLength(links);
  },
);

test.each([
  [[], [["Unmonitor"], ["Search", "Choose a release"]]],
  [[sceneDownload()], [["Unmonitor", "Remove download"]]],
])("the buttons of a scene with the downloads %j stand in rows", async (downloads, rows) => {
  await mount(view({ downloads }));

  const buttonsIn = (row: Element) =>
    [...row.querySelectorAll("button")].map((button) => button.textContent);
  const controls = control("Unmonitor").parentElement!.parentElement!;
  expect([...controls.children].map(buttonsIn).filter((row) => row.length > 0)).toEqual(rows);
});

const REMOVE = "scene/1/remove-download";
const DOWNLOADING = view({ downloads: [sceneDownload()] });
const buttonNames = () => screen.getAllByRole("button").map((button) => button.textContent);

async function confirmRemoval(user: ReturnType<typeof userEvent.setup>): Promise<void> {
  await user.click(control("Remove download"));
  const dialog = screen.getByRole("dialog", { name: "Remove download" });
  await user.click(within(dialog).getByRole("button", { name: "Remove download" }));
}

test("Remove download stands in place of Search and asks before it sends", async () => {
  const user = userEvent.setup();
  await mount(DOWNLOADING);
  expect(buttonNames()).toEqual(["Unmonitor", "Remove download", "Exclude"]);

  await user.click(control("Remove download"));
  const dialog = screen.getByRole("dialog", { name: "Remove download" });
  expect(dialog.textContent).toContain(
    "Whisparr deletes the running downloads of this scene and all their files, including downloads you added yourself. If one of these files is a video in Cove, it is deleted too.\n\nWhisparr also stops monitoring the scene, so it does not download it again by itself.",
  );
  await user.click(within(dialog).getByRole("button", { name: "Cancel" }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(callsTo("POST", REMOVE)).toEqual([]);
});

test("a removal waits, then the tab and its line say the same", async () => {
  const user = userEvent.setup();
  const answer = Promise.withResolvers<DownloadRemovalResult>();
  onRoute("POST", REMOVE, () => answer.promise);
  await mount(DOWNLOADING);
  await confirmRemoval(user);

  const waits = control(`Remove download. ${copy.WAITING_FOR_WHISPARR}`);
  expect(waits.getAttribute("aria-disabled")).toBe("true");
  expect(screen.getByRole("progressbar")).toBeTruthy();

  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  answer.resolve(removalResult());

  expect(await screen.findByText("Download removed. The scene is not monitored.")).toBeTruthy();
  expect(screen.queryByRole("progressbar")).toBeNull();
  expect(buttonNames()).toEqual(["Monitor", "Search", "Choose a release", "Exclude"]);
  expect(callsTo("POST", REMOVE)).toHaveLength(1);
});

test.each([
  [
    removalResult(),
    "Download removed. The scene is not monitored.",
    ["Monitor", "Search", "Choose a release", "Exclude"],
  ],
  [
    removalResult({ outcome: "notRemoved", refusal: refusal("instanceRefused") }),
    "Whisparr could not remove the download, so it is still running. Try again. The scene is not monitored.",
    ["Monitor", "Remove download", "Exclude"],
  ],
])(
  "a removal that still runs when the user comes back to the video takes no other press, and tells what it did",
  async (answer, line, buttons) => {
    const cache = createSetupQueryClient();
    const running = Promise.withResolvers<DownloadRemovalResult>();
    onRoute("POST", REMOVE, () => running.promise);
    await mount(DOWNLOADING, cache);
    await confirmRemoval(userEvent.setup());
    cleanup();

    await mount(DOWNLOADING, cache);
    expect(buttonNames()).toEqual(["Unmonitor", "Remove download", "Exclude"]);
    await userEvent.setup().click(control(`Unmonitor. ${copy.WAITING_FOR_WHISPARR}`));
    expect(callsTo("POST", "scene/1/unmonitor")).toEqual([]);

    const downloads = answer.outcome === "removed" ? [] : [sceneDownload()];
    onRoute("GET", "scene/1", view({ state: "unmonitored", downloads }));
    running.resolve(answer);

    expect(await screen.findByText(line)).toBeTruthy();
    expect(buttonNames()).toEqual(buttons);
  },
);

test("a removal that ended while the user was away does not come back", async () => {
  const cache = createSetupQueryClient();
  onRoute("POST", REMOVE, removalResult());
  await mount(DOWNLOADING, cache);
  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  await confirmRemoval(userEvent.setup());
  await screen.findByText("Download removed. The scene is not monitored.");
  cleanup();

  await mount(view({ state: "unmonitored" }), cache);

  expect(screen.queryByText("Download removed. The scene is not monitored.")).toBeNull();
  expect(control("Monitor").getAttribute("aria-disabled")).toBeNull();
});

test("a removal is told where the scene could not be read after it", async () => {
  onRoute("POST", REMOVE, removalResult());
  await mount(DOWNLOADING);
  onRoute("GET", "scene/1", errorAnswer(403, permissionDenial("videos.read")));
  await confirmRemoval(userEvent.setup());

  expect(await screen.findByText("Download removed. The scene is not monitored.")).toBeTruthy();
});

test("the line about a download that may still run does not say to try again", async () => {
  onRoute(
    "POST",
    REMOVE,
    removalResult({
      outcome: "notRemoved",
      refusal: refusal("didNotReachWhisparr"),
    }),
  );
  await mount(DOWNLOADING);
  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  await confirmRemoval(userEvent.setup());

  expect(
    await screen.findByText(
      "Cove could not confirm that the download was removed. Check Whisparr's Activity → Queue. The scene is not monitored.",
    ),
  ).toBeTruthy();
  expect(buttonNames()).toEqual(["Monitor", "Search", "Choose a release", "Exclude"]);
});

test("a second key press after a removal starts no search", async () => {
  const user = userEvent.setup();
  onRoute("POST", REMOVE, removalResult());
  await mount(DOWNLOADING);
  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  await confirmRemoval(user);
  await screen.findByText("Download removed. The scene is not monitored.");

  await user.keyboard("{Enter}");
  expect(callsTo("POST", "scene/1/search")).toEqual([]);
  expect(callsTo("POST", "scene/1/monitor")).toEqual([]);
});

test("a download that Whisparr kept can be removed again", async () => {
  const user = userEvent.setup();
  onRoute(
    "POST",
    REMOVE,
    removalResult({ outcome: "notRemoved", refusal: refusal("instanceRefused") }),
  );
  await mount(DOWNLOADING);
  onRoute("GET", "scene/1", view({ state: "unmonitored", downloads: [sceneDownload()] }));
  await confirmRemoval(user);

  await screen.findByText(
    "Whisparr could not remove the download, so it is still running. Try again. The scene is not monitored.",
  );
  expect(screen.getByText("Monitor can download this scene again.")).toBeTruthy();
  expect(control("Remove download").getAttribute("aria-disabled")).toBeNull();
});

test("an account that lost the right to delete files is told so", async () => {
  onRoute("POST", REMOVE, errorAnswer(403, permissionDenial("files.delete")));
  await mount(DOWNLOADING);
  onRoute("GET", "scene/1", view({ downloads: [sceneDownload({ canBeRemoved: false })] }));
  await confirmRemoval(userEvent.setup());

  expect(
    await screen.findByText(
      "You need the Files delete permission to remove downloads. Nothing was changed.",
    ),
  ).toBeTruthy();
  expect(buttonNames()).toEqual(["Unmonitor", "Exclude"]);
});

test("a verb pressed after a removal takes the line of the removal away", async () => {
  const user = userEvent.setup();
  onRoute("POST", REMOVE, removalResult());
  onRoute("POST", "scene/1/monitor", sceneActionResult());
  await mount(DOWNLOADING);
  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  await confirmRemoval(user);
  await screen.findByText("Download removed. The scene is not monitored.");

  await user.click(control("Monitor"));
  await waitFor(() =>
    expect(screen.queryByText("Download removed. The scene is not monitored.")).toBeNull(),
  );
});
