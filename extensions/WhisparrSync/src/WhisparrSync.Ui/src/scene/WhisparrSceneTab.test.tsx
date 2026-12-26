// @vitest-environment jsdom
import { afterEach, beforeEach, test, expect, vi } from "vitest";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

// First, because the generated client it reaches binds the host module this file mocks.
import {
  callsTo,
  errorAnswer,
  hostCalls,
  neverAnswers,
  onRoute,
  resetHost,
} from "../common/lib/testHost";
import { onCardsChanged } from "../common/lib/cardsChanged";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import type { Sent } from "../common/lib/testRoutes";
import {
  jobStatus,
  permissionDenial,
  sceneDetail,
  setupFailing,
  setupIncomplete,
} from "../common/lib/testAnswers";
import { answerSetup, answerSetupReadAgain, createSetupQueryClient } from "../common/lib/testSetup";
import * as copy from "../common/ui/copy";
import { STATE_VOCABULARY } from "../common/ui/stateVocabularyLogic";
import type { SceneActionResult, SceneDetailView } from "../wire";
import { WhisparrSceneTab } from "./WhisparrSceneTab";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(() => {
  resetHost();
});

afterEach(cleanup);

function view(overrides: Partial<Sent<SceneDetailView>> = {}): Sent<SceneDetailView> {
  return sceneDetail({ state: "monitored", ...overrides });
}

function answer(overrides: Partial<Sent<SceneActionResult>> = {}): Sent<SceneActionResult> {
  return {
    refusal: "none",
    searchIsWithWhisparr: false,
    goneQualityProfile: null,
    libraryPath: null,
    ...overrides,
  };
}

async function mount(
  answered: Sent<SceneDetailView>,
  setup = createSetupQueryClient(),
): Promise<void> {
  onRoute("GET", "scene/1", answered);
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, setup));
  await screen.findByText(STATE_VOCABULARY[answered.state].label);
}

const SCENE_NOT_READ = "Cove could not read this scene from Whisparr";

const NOT_REACHED = "Cove could not reach Whisparr";

/** One notice's box as a reader hears it: its heading, then its text. */
const notices = () =>
  screen
    .queryAllByRole("region")
    .map((box) => [
      box.querySelector("h4")?.textContent,
      box.querySelector("p")?.textContent ?? null,
    ]);

const labels = () => screen.queryAllByRole("term").map((label) => label.textContent);

const values = () => screen.queryAllByRole("definition").map((value) => value.textContent);

function control(name: string): HTMLButtonElement {
  return screen.getByRole<HTMLButtonElement>("button", { name });
}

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

test("the instance's own names are drawn verbatim, with the full text reachable", async () => {
  await mount(
    view({
      qualityName: "WEBDL-1080p",
      qualityProfileName: "Any but the very worst thing an indexer ever listed",
      cutoffName: "WEBDL-1080p",
    }),
  );

  expect(labels()).toEqual([
    copy.SCENE_FACT_QUALITY,
    copy.SCENE_FACT_PROFILE,
    copy.SCENE_FACT_UPGRADES,
  ]);
  expect(values()).toEqual([
    "WEBDL-1080p",
    "Any but the very worst thing an indexer ever listed",
    "WEBDL-1080p",
  ]);

  // The value truncates, so the whole of it stays reachable in the title.
  const wide = screen.getAllByRole("definition")[1];
  expect(wide.className).toContain("truncate");
  expect(wide.getAttribute("title")).toBe("Any but the very worst thing an indexer ever listed");
});

test("a scene Whisparr is downloading draws the stage and how far it is", async () => {
  await mount(view({ download: { stage: "downloading", percent: 45 } }));

  const bar = screen.getByRole("progressbar", { name: "Downloading" });
  expect(bar.getAttribute("aria-valuenow")).toBe("45");
  expect(screen.getByText("45%")).toBeTruthy();
});

test("a queued scene draws its stage and no progress", async () => {
  await mount(view({ download: { stage: "queued", percent: null } }));

  expect(screen.getByText("Queued")).toBeTruthy();
  expect(screen.queryByRole("progressbar")).toBeNull();
});

test("a download Whisparr did not import is a notice, not progress", async () => {
  await mount(view({ download: { stage: "importBlocked", percent: null } }));

  expect(notices()).toEqual([
    [
      "Unable to import automatically",
      "Whisparr downloaded this scene but did not import it. Finish the import in Whisparr's Activity → Queue.",
    ],
  ]);
  expect(screen.getAllByText("Unable to import automatically")).toHaveLength(1);
});

// Exclusion stops an add and not a download, so the queue can still hold an excluded scene.
test("a download that needs the reader is named on an excluded scene too", async () => {
  await mount(view({ state: "excluded", download: { stage: "importBlocked", percent: null } }));

  expect(screen.getByRole("region", { name: "Unable to import automatically" })).toBeTruthy();
});

test("a profile read that established nothing keeps the named fact and says so", async () => {
  await mount(view({ qualityName: "WEBDL-1080p", profileReadDidNotComplete: true }));

  expect(notices()).toEqual([["Cove could not read the quality profile from Whisparr", null]]);
  expect(screen.getByRole("button", { name: "Try again" })).toBeTruthy();
  expect(labels()).toEqual([copy.SCENE_FACT_QUALITY]);
  expect(values()).toEqual(["WEBDL-1080p"]);
});

test("a scene with more than one thing to read again offers one Try again", async () => {
  answerSetupReadAgain();
  await mount(view({ state: "statusUnknown", profileReadDidNotComplete: true }));
  expect(screen.getAllByRole("button", { name: "Try again" })).toHaveLength(1);

  onRoute("GET", "scene/1", () => Promise.reject(new Error("nothing answered")));
  await userEvent.setup().click(control("Try again"));

  await screen.findByRole("region", { name: "Cove could not read this again" });
  expect(notices()).toHaveLength(2);
  expect(screen.getAllByRole("button", { name: "Try again" })).toHaveLength(1);
});

test.each([
  [
    "noIdentityInThisNamespace",
    "This video has no StashDB ID",
    'Whisparr finds scenes only by StashDB ID. Add it under "Remote IDs" on the video\'s Edit tab.',
  ],
  [
    "severalIdentitiesInThisNamespace",
    "This video has more than one StashDB ID",
    'Remove the wrong ones under "Remote IDs" on the video\'s Edit tab.',
  ],
] as const)(
  "a %s answer names the missing ID, states its reason and draws no fact block",
  async (refusal, title, body) => {
    onRoute(
      "GET",
      "scene/1",
      view({
        refusal,
        state: "statusUnknown",
        source: "stashDb",
      }),
    );
    render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient()));

    expect(await screen.findByRole("region", { name: title })).toBeTruthy();
    expect(notices()).toEqual([[title, body]]);
    expect(screen.getByRole("group", { name: "Whisparr, No usable ID" })).toBeTruthy();
    expect(labels()).toEqual([]);
  },
);

const FILE_WARNING =
  "Whisparr downloads this scene again when your indexers offer it. Link your file to stop that.";

const LINK_RESULT = "1 given a folder of their own, 1 linked, 1 recorded by Whisparr, 0 refused.";

// The run completes at once, and the read made as it ends still finds no file, because Whisparr
// has not yet run its import. Answers when the run was reported ended.
async function linkBeforeWhisparrImports(): Promise<number> {
  let runEndedAt = 0;
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", () => {
    runEndedAt = Date.now();
    return jobStatus("completed", { summary: LINK_RESULT });
  });
  await mount(view({ coveFileNotInWhisparr: true }));
  expect(screen.getByText(FILE_WARNING)).toBeTruthy();

  await userEvent.setup().click(control("Link my file"));

  expect(await screen.findByText(LINK_RESULT)).toBeTruthy();
  await waitFor(() => {
    expect(callsTo("GET", "scene/1")).toHaveLength(2);
  });
  expect(screen.getByText(FILE_WARNING)).toBeTruthy();
  return runEndedAt;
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

test("a run whose result cannot be read says so, and the scene is read again", async () => {
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", errorAnswer(404));
  await mount(view({ coveFileNotInWhisparr: true }));
  onRoute("GET", "scene/1", view());

  await userEvent.setup().click(control("Link my file"));

  await waitFor(() => {
    expect(screen.queryByText(FILE_WARNING)).toBeNull();
  });
  expect(screen.getAllByRole("status").map((line) => line.textContent)).toContain(
    "Cove could not read the job's result. Check Settings → Operations → Jobs.",
  );
});

test("a file Whisparr lacks is warned of, linked, and read again until Whisparr records it", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    await linkBeforeWhisparrImports();

    onRoute("GET", "scene/1", view());
    await act(() => vi.advanceTimersByTimeAsync(2_000));

    await waitFor(() => {
      expect(screen.queryByText(FILE_WARNING)).toBeNull();
    });
    expect(screen.queryByRole("button", { name: "Link my file" })).toBeNull();
    expect(screen.getByText(LINK_RESULT)).toBeTruthy();

    const reads = callsTo("GET", "scene/1").length;
    await act(() => vi.advanceTimersByTimeAsync(30_000));
    expect(callsTo("GET", "scene/1")).toHaveLength(reads);
  } finally {
    vi.useRealTimers();
  }
});

test("a read that does not reach Whisparr while it imports is followed by one that finds the file", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    await linkBeforeWhisparrImports();

    onRoute(
      "GET",
      "scene/1",
      view({
        refusal: "didNotReachWhisparr",
        state: "statusUnknown",
        coveFileNotInWhisparr: false,
      }),
    );
    await act(() => vi.advanceTimersByTimeAsync(2_000));
    expect(await screen.findByRole("region", { name: NOT_REACHED })).toBeTruthy();

    onRoute("GET", "scene/1", view());
    await act(() => vi.advanceTimersByTimeAsync(2_000));

    expect(await screen.findByText(LINK_RESULT)).toBeTruthy();
    expect(screen.queryByText(FILE_WARNING)).toBeNull();
  } finally {
    vi.useRealTimers();
  }
});

test("a file Whisparr never records is read again for two minutes after the run, then left", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    const runEndedAt = await linkBeforeWhisparrImports();
    let lastReadAfterMs = 0;
    onRoute("GET", "scene/1", () => {
      lastReadAfterMs = Date.now() - runEndedAt;
      return view({ coveFileNotInWhisparr: true });
    });

    await act(() => vi.advanceTimersByTimeAsync(180_000));

    // The reads are two seconds apart, so the last one inside the two minutes falls in this span.
    expect(lastReadAfterMs).toBeGreaterThan(118_000);
    expect(lastReadAfterMs).toBeLessThanOrEqual(120_000);
    expect(screen.getByText(FILE_WARNING)).toBeTruthy();
  } finally {
    vi.useRealTimers();
  }
});

test("a failed first read keeps the heading, says so with the unknown chip, and reads again on Try again", async () => {
  onRoute("GET", "scene/1", () => Promise.reject(new Error("nothing answered")));
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient()));

  expect(await screen.findByText(SCENE_NOT_READ)).toBeTruthy();
  expect(screen.getByRole("heading", { name: copy.WHISPARR_LOGO_NAME })).toBeTruthy();
  expect(screen.getByText(copy.STATE_STATUS_UNKNOWN)).toBeTruthy();

  onRoute("GET", "scene/1", view());
  await userEvent.setup().click(control("Try again"));

  expect(await screen.findByText(copy.STATE_MONITORED)).toBeTruthy();
  expect(screen.queryByText(SCENE_NOT_READ)).toBeNull();
  expect(document.activeElement).toBe(screen.getByRole("group", { name: "Whisparr, Monitored" }));
});

// Reading again needs the same permission the refused read needed, so it would be refused too.
const NEEDS_VIDEOS_VIEW = "It needs the Videos view permission.";

test("a first read refused for want of the Videos view permission says so and offers nothing to press", async () => {
  onRoute("GET", "scene/1", errorAnswer(403, permissionDenial("videos.read")));
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient()));

  await screen.findByRole("region");
  expect(notices()).toEqual([["Your Cove account cannot read Whisparr status", NEEDS_VIDEOS_VIEW]]);
  expect(screen.queryAllByRole("button")).toEqual([]);
});

test("a setup read refused for want of the Videos view permission says so and is not read again", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    onRoute("GET", "setup", errorAnswer(403, permissionDenial("videos.read")));
    await mount(view(), createTestQueryClient());

    await screen.findByRole("region");
    expect(notices()).toEqual([
      ["Your Cove account cannot read the Whisparr Sync setup", NEEDS_VIDEOS_VIEW],
    ]);
    await act(() => vi.advanceTimersByTimeAsync(60_000));
    expect(callsTo("GET", "setup")).toHaveLength(1);
  } finally {
    vi.useRealTimers();
  }
});

test("a read back refused for want of the Videos view permission keeps the facts and offers no Try again", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", answer());
  await mount(view({ qualityName: "WEBDL-1080p" }));

  onRoute("GET", "scene/1", errorAnswer(403, permissionDenial("videos.read")));
  await user.click(control(copy.VERB_LABEL.search));

  await screen.findByRole("region");
  expect(notices()).toEqual([
    [
      "Cove could not read this again",
      `These are the last values it read. Your Cove account cannot read Whisparr status. ${NEEDS_VIDEOS_VIEW}`,
    ],
  ]);
  expect(values()).toEqual(["WEBDL-1080p"]);
  expect(screen.queryByRole("button", { name: "Try again" })).toBeNull();
});

test("a scene whose status could not be read says so and offers only Try again", async () => {
  const user = userEvent.setup();
  answerSetup();
  await mount(view({ state: "statusUnknown" }));

  expect(notices()).toEqual([[SCENE_NOT_READ, null]]);
  expect(screen.getAllByRole("button")).toHaveLength(1);

  onRoute("GET", "scene/1", view());
  await user.click(screen.getByRole("button", { name: "Try again" }));

  await waitFor(() => {
    expect(notices()).toEqual([]);
  });
  expect(callsTo("GET", "scene/1")).toHaveLength(2);
});

// While the server holds a setup reading that found Whisparr unreachable, it answers every read
// from it and sends nothing to Whisparr.
test("a read that did not reach Whisparr offers Try again, which reads the setup again and then the scene", async () => {
  answerSetupReadAgain();
  onRoute("GET", "scene/1", view({ refusal: "didNotReachWhisparr", state: "statusUnknown" }));
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient()));
  await screen.findByRole("region");
  expect(notices()).toEqual([[NOT_REACHED, "Check that Whisparr is running."]]);

  onRoute("GET", "scene/1", view());
  await userEvent.setup().click(control("Try again"));

  expect(await screen.findByRole("button", { name: copy.VERB_LABEL.search })).toBeTruthy();
  expect(screen.queryByRole("button", { name: "Try again" })).toBeNull();
  expect(hostCalls.map((call) => `${call.method} ${call.route}`)).toEqual([
    "GET scene/1",
    "POST setup/read-again",
    "GET scene/1",
  ]);
});

test("a read Whisparr refused for its API key says so and offers no Try again", async () => {
  const keyRejected = setupFailing({
    kind: "connection",
    subject: null,
    reason: "keyRejected",
    agreement: null,
  });
  onRoute("GET", "scene/1", view({ refusal: "didNotReachWhisparr", state: "statusUnknown" }));
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient(keyRejected)));

  await screen.findByRole("region");
  expect(notices()).toEqual([
    [
      "Whisparr refused the API key",
      "Copy the key from Whisparr's Settings → General into Settings → Extensions → Whisparr Sync.",
    ],
  ]);
  expect(screen.queryAllByRole("button")).toEqual([]);
});

test("a verb holds every control until it is answered, then the scene is read back", async () => {
  const user = userEvent.setup();
  let settle: () => void = () => undefined;
  onRoute(
    "POST",
    "scene/1/search",
    () =>
      new Promise((resolve) => {
        settle = () => {
          resolve(answer());
        };
      }),
  );
  const changed: number[][] = [];
  const stop = onCardsChanged((_kind, coveIds) => changed.push([...coveIds]));
  try {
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

    settle();

    await waitFor(() => {
      expect(callsTo("GET", "scene/1")).toHaveLength(2);
    });
    expect(control(copy.VERB_LABEL.search).getAttribute("aria-disabled")).toBeNull();
    expect(changed).toEqual([[1]]);
  } finally {
    stop();
  }
});

test("an add refused because the chosen quality profile is gone names that profile", async () => {
  onRoute(
    "POST",
    "scene/1/add",
    answer({ refusal: "chosenQualityProfileGone", goneQualityProfile: "Any 1080p" }),
  );
  await mount(view({ state: "notAdded" }));

  await userEvent.setup().click(control("Add to Whisparr"));

  await waitFor(() => {
    expect(document.body.textContent).toContain(
      "Any 1080p is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.",
    );
  });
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

test("the scene is read again after an Exclude with no answer, which can have unmonitored it", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/exclude", () => Promise.reject(new Error("nothing answered")));
  await mount(view());

  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  await user.click(control("Exclude"));

  expect(await screen.findByRole("button", { name: "Monitor" })).toBeTruthy();
});

test("an add the instance cannot place is stated on screen with the settings path as a link", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/add", answer({ refusal: "noAgreedRootForThisEntity" }));
  await mount(view({ state: "notAdded" }));

  await user.click(control(copy.SCENE_ADD));

  const link = await screen.findByRole("link", { name: "Settings → Extensions → Whisparr Sync" });
  expect(link.getAttribute("href")).toBe("/settings/whisparr-sync");
  expect(link.closest("button")).toBeNull();
  expect(link.parentElement?.textContent).toBe(
    'Cove does not know this folder\'s path in Whisparr. Enter it under "Library paths" in Settings → Extensions → Whisparr Sync.',
  );
});

test("an add in a library path with no root folder names the path", async () => {
  onRoute(
    "POST",
    "scene/1/add",
    answer({ refusal: "noRootFolderInThisLibraryPath", libraryPath: "/archive" }),
  );
  await mount(view({ state: "notAdded" }));

  await userEvent.setup().click(control(copy.SCENE_ADD));

  expect(
    await screen.findByText(
      "Whisparr has no root folder for /archive. Add one in Whisparr's Settings → Media Management.",
    ),
  ).toBeTruthy();
});

test.each([
  [true, 1],
  [false, 0],
])(
  "a refused add links the settings path only for an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    const user = userEvent.setup();
    onRoute("POST", "scene/1/add", answer({ refusal: "noAgreedRootForThisEntity" }));
    await mount(
      view({ state: "notAdded" }),
      createSetupQueryClient(undefined, { canChangeWhisparr: true, canOpenSettings }),
    );

    await user.click(control(copy.SCENE_ADD));

    const sentence =
      'Cove does not know this folder\'s path in Whisparr. Enter it under "Library paths" in Settings → Extensions → Whisparr Sync.';
    expect(
      await screen.findByText(
        (_, element) =>
          element?.getAttribute("role") === "status" && element.textContent === sentence,
      ),
    ).toBeDefined();
    expect(
      screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
    ).toHaveLength(links);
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

test("a failed read back keeps the facts it had and says the read did not complete", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", answer());
  await mount(view({ qualityName: "WEBDL-1080p" }));

  onRoute("GET", "scene/1", () => Promise.reject(new Error("nothing answered")));
  await user.click(control(copy.VERB_LABEL.search));

  await screen.findByRole("region");
  expect(notices()).toEqual([
    ["Cove could not read this again", "These are the last values it read."],
  ]);
  expect(values()).toEqual(["WEBDL-1080p"]);
});

// The host keeps this tab across a navigation between two video pages, so a verb started on the
// first can settle after the second has mounted.
test("a verb settling for a video no longer on screen changes nothing on the one that is", async () => {
  const user = userEvent.setup();
  let settle: () => void = () => undefined;
  onRoute(
    "POST",
    "scene/1/exclude",
    () =>
      new Promise((resolve) => {
        settle = () => {
          resolve(answer({ refusal: "instanceRefused" }));
        };
      }),
  );
  onRoute("GET", "scene/2", view({ state: "unmonitored" }));
  const client = createSetupQueryClient();
  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  const { rerender } = render(withQueryClient(<WhisparrSceneTab entityId={1} />, client));
  await user.click(await screen.findByRole("button", { name: copy.VERB_LABEL.exclude }));

  rerender(withQueryClient(<WhisparrSceneTab entityId={2} />, client));
  await waitFor(() => {
    expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull();
  });

  // The first video's answer is announced to the cards, which is how its settling is observed.
  const changed: number[][] = [];
  const stop = onCardsChanged((_kind, coveIds) => changed.push([...coveIds]));
  try {
    settle();
    await waitFor(() => {
      expect(changed).toEqual([[1]]);
    });
  } finally {
    stop();
  }

  expect(screen.queryByText(copy.INSTANCE_REFUSED)).toBeNull();
  expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull();
});

test("a link job is still followed when the reader comes back to its video", async () => {
  const user = userEvent.setup();
  let end: () => void = () => undefined;
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute(
    "GET",
    "job-status/job-1",
    () =>
      new Promise((resolve) => {
        end = () => {
          resolve(jobStatus("completed", { summary: LINK_RESULT }));
        };
      }),
  );
  onRoute("GET", "scene/1", view({ coveFileNotInWhisparr: true }));
  onRoute("GET", "scene/2", view({ coveFileNotInWhisparr: true }));
  const client = createSetupQueryClient();
  const { rerender } = render(withQueryClient(<WhisparrSceneTab entityId={1} />, client));
  await user.click(await screen.findByRole("button", { name: "Link my file" }));
  const running = `Linking your file. ${copy.WAITING_FOR_WHISPARR}`;
  await screen.findByRole("button", { name: running });

  rerender(withQueryClient(<WhisparrSceneTab entityId={2} />, client));
  expect(await screen.findByRole("button", { name: "Link my file" })).toBeTruthy();
  rerender(withQueryClient(<WhisparrSceneTab entityId={1} />, client));
  expect(await screen.findByRole("button", { name: running })).toBeTruthy();

  onRoute("GET", "scene/1", view());
  end();

  expect(await screen.findByText(LINK_RESULT)).toBeTruthy();
  await waitFor(() => {
    expect(screen.queryByText(FILE_WARNING)).toBeNull();
  });
});

test("focus moves to the heading when the next video takes the focused button away", async () => {
  const user = userEvent.setup();
  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  const client = createSetupQueryClient();
  const { rerender } = render(withQueryClient(<WhisparrSceneTab entityId={1} />, client));
  await screen.findByRole("button", { name: copy.VERB_LABEL.monitor });
  await user.tab();
  expect(document.activeElement).toBe(control(copy.VERB_LABEL.monitor));

  onRoute("GET", "scene/2", neverAnswers);
  rerender(withQueryClient(<WhisparrSceneTab entityId={2} />, client));

  expect(document.activeElement).toBe(screen.getByRole("group", { name: /^Whisparr/ }));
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

test("focus moves to the scene's new state when the pressed button goes away", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/add", answer());
  await mount(view({ state: "notAdded" }));
  expect(document.activeElement).toBe(document.body);

  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  await user.click(control(copy.SCENE_ADD));

  expect(await screen.findByRole("button", { name: copy.VERB_LABEL.monitor })).toBeTruthy();
  expect(document.activeElement).toBe(screen.getByRole("group", { name: "Whisparr, Unmonitored" }));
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

test("focus is left alone when the reader moved away before the button went", async () => {
  const user = userEvent.setup();
  let settle: () => void = () => undefined;
  onRoute(
    "POST",
    "scene/1/add",
    () =>
      new Promise((resolve) => {
        settle = () => {
          resolve(answer());
        };
      }),
  );
  await mount(view({ state: "notAdded" }));
  await user.click(control(copy.SCENE_ADD));
  await user.click(document.body);

  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  settle();

  expect(await screen.findByRole("button", { name: copy.VERB_LABEL.monitor })).toBeTruthy();
  expect(document.activeElement).toBe(document.body);
});

test("focus stays on the monitoring button when its press changes its name", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/monitor", answer());
  await mount(view({ state: "unmonitored" }));

  onRoute("GET", "scene/1", view({ state: "monitored" }));
  await user.click(control(copy.VERB_LABEL.monitor));

  const unmonitor = await screen.findByRole("button", { name: copy.VERB_LABEL.unmonitor });
  expect(document.activeElement).toBe(unmonitor);
});
