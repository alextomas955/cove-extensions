// @vitest-environment jsdom
import { expect, test, vi } from "vitest";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { onlineManager } from "@tanstack/react-query";

import { callsTo, errorAnswer, hostCalls, neverAnswers, onRoute } from "../common/lib/testHost";
import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { permissionDenial, sceneActionResult, setupFailing } from "../common/lib/testAnswers";
import { answerSetup, answerSetupReadAgain, createSetupQueryClient } from "../common/lib/testSetup";
import * as copy from "../common/ui/copy";
import { whisparrSyncGetSceneDetailQueryKey, type SceneActionResult } from "../wire";
import * as sceneCopy from "./sceneCopy";
import { WhisparrSceneTab } from "./WhisparrSceneTab";
import {
  control,
  view,
  mount,
  values,
  notices,
  NOT_REACHED,
  SCENE_NOT_READ,
  labels,
} from "./testSceneTab";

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

test("a tab opened while the browser is offline says that the scene was not read", async () => {
  onRoute("GET", "scene/1", view());
  onlineManager.setOnline(false);
  try {
    render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient()));

    expect(await screen.findByText(SCENE_NOT_READ)).toBeTruthy();
  } finally {
    act(() => onlineManager.setOnline(true));
  }
  expect(await screen.findByText(copy.STATE_MONITORED)).toBeTruthy();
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
  onRoute("GET", "setup", errorAnswer(403, permissionDenial("videos.read")));
  await mount(view(), createTestQueryClient());

  await screen.findByRole("region");
  expect(notices()).toEqual([
    ["Your Cove account cannot read the Whisparr Sync setup", NEEDS_VIDEOS_VIEW],
  ]);
  await act(() => vi.advanceTimersByTimeAsync(60_000));
  expect(callsTo("GET", "setup")).toHaveLength(1);
});

test("a read back refused for want of the Videos view permission keeps the facts and offers no Try again", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", sceneActionResult());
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

  await waitFor(() => expect(notices()).toEqual([]));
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
  const keyRejected = setupFailing({ kind: "connection", reason: "keyRejected" });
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

test("a Whisparr that is too old is stated and offers no Try again", async () => {
  const tooOld = setupFailing({ kind: "connection", reason: "versionTooOld" });
  onRoute("GET", "scene/1", view({ refusal: "whisparrTooOld", state: "statusUnknown" }));
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient(tooOld)));

  await screen.findByRole("region");
  expect(notices()).toEqual([
    ["Whisparr is too old for Whisparr Sync", "Update Whisparr to its newest develop version."],
  ]);
  expect(screen.queryAllByRole("button")).toEqual([]);
});

test("a failed read back keeps the facts it had and says the read did not complete", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", sceneActionResult());
  await mount(view({ qualityName: "WEBDL-1080p" }));

  onRoute("GET", "scene/1", () => Promise.reject(new Error("nothing answered")));
  await user.click(control(copy.VERB_LABEL.search));

  await screen.findByRole("region");
  expect(notices()).toEqual([
    ["Cove could not read this again", "These are the last values it read."],
  ]);
  expect(values()).toEqual(["WEBDL-1080p"]);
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

// Cove's queue moves to the next video by itself, so a key meant for this one would act on that one.
test("focus moves to the heading when the next video shows the same button at once", async () => {
  const user = userEvent.setup();
  const client = createSetupQueryClient();
  client.setQueryData(
    whisparrSyncGetSceneDetailQueryKey({ path: { coveId: 2 } }),
    view({ state: "unmonitored" }),
  );
  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  const { rerender } = render(withQueryClient(<WhisparrSceneTab entityId={1} />, client));
  await screen.findByRole("button", { name: copy.VERB_LABEL.monitor });
  await user.tab();

  rerender(withQueryClient(<WhisparrSceneTab entityId={2} />, client));

  expect(control(copy.VERB_LABEL.monitor)).toBeTruthy();
  expect(document.activeElement).toBe(screen.getByRole("group", { name: "Whisparr, Unmonitored" }));
  await user.keyboard("{Enter}");
  expect(callsTo("POST", "scene/2/monitor")).toEqual([]);
});

test("focus moves to the scene's new state when the pressed button goes away", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/add", sceneActionResult());
  await mount(view({ state: "notAdded" }));
  expect(document.activeElement).toBe(document.body);

  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  await user.click(control(sceneCopy.SCENE_ADD));

  expect(await screen.findByRole("button", { name: copy.VERB_LABEL.monitor })).toBeTruthy();
  expect(document.activeElement).toBe(screen.getByRole("group", { name: "Whisparr, Unmonitored" }));
});

test("focus is left alone when the reader moved away before the button went", async () => {
  const user = userEvent.setup();
  const settled = Promise.withResolvers<SceneActionResult>();
  onRoute("POST", "scene/1/add", () => settled.promise);
  await mount(view({ state: "notAdded" }));
  await user.click(control(sceneCopy.SCENE_ADD));
  await user.click(document.body);

  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  settled.resolve(sceneActionResult());

  expect(await screen.findByRole("button", { name: copy.VERB_LABEL.monitor })).toBeTruthy();
  expect(document.activeElement).toBe(document.body);
});

test("focus stays on the monitoring button when its press changes its name", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/monitor", sceneActionResult());
  await mount(view({ state: "unmonitored" }));

  onRoute("GET", "scene/1", view({ state: "monitored" }));
  await user.click(control(copy.VERB_LABEL.monitor));

  const unmonitor = await screen.findByRole("button", { name: copy.VERB_LABEL.unmonitor });
  expect(document.activeElement).toBe(unmonitor);
});
