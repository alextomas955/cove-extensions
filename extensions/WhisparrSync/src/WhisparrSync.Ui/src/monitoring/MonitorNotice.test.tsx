// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { neverAnswers, onRoute } from "../common/lib/testHost";
import { jobStatus, monitoringView } from "../common/lib/testAnswers";
import { SCOPE_ALL_SCENES, SCOPE_FUTURE_SCENES } from "../common/ui/copy";
import { type BulkJobState } from "../wire";
import {
  answers,
  STARTED,
  DECLINED,
  answerEntityRoutes,
  studio,
  control,
  REFUSED,
  NOT_FINISHED,
  answered,
  notices,
  noticeRegion,
  confirm,
  posted,
  reads,
  openMenu,
  pressReflectOwned,
} from "./testMonitorControl";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(answerEntityRoutes);

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.restoreAllMocks();
});

test("while Whisparr has not answered a press, a line under the closed menu says Cove is waiting", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = neverAnswers;
  render(studio(1));

  await pressReflectOwned(user);

  expect(screen.queryByRole("menu")).toBeNull();
  expect(notices()).toEqual(["Cove is waiting for Whisparr."]);
});

test("an action the server answered and refused states the reason, until the next gesture", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => DECLINED;
  render(studio(1));

  await pressReflectOwned(user);

  await waitFor(() => {
    expect(notices()).toEqual([REFUSED]);
  });
  expect(posted()).toEqual(["entity/studio/1/reflect-owned"]);

  answers.job = () => STARTED;
  onRoute("GET", "job-status/job-1", jobStatus("running"));
  await pressReflectOwned(user);

  await waitFor(() => {
    expect(notices()).toEqual([
      "The job is running. Its result will be in Settings → Operations → Jobs.",
    ]);
  });
});

test.each([
  ["pending", "The job waits for other jobs. Its result will be in Settings → Operations → Jobs."],
  ["running", "The job is running. Its result will be in Settings → Operations → Jobs."],
] as const)("a %s job the action started is stated while it goes on", async (state, sentence) => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  onRoute("GET", "job-status/job-1", jobStatus(state));
  render(studio(1));

  await pressReflectOwned(user);

  await waitFor(() => {
    expect(notices()).toEqual([sentence]);
  });
});

// Monitoring a scope changes the entity directly and starts no run, so the press states what it
// left.
test("a scope change that started no run states the scope it left", async () => {
  const user = userEvent.setup();
  answers.change = () => monitoringView({ monitored: true, scope: "futureScenes" });
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);

  await waitFor(() => {
    expect(notices()).toEqual(["Monitored: new releases."]);
  });
});

// The change and the job it starts have one line between them: the change until the job fails.
test.each([
  [
    "stopped",
    jobStatus("cancelled", { summary: "2 files linked, then cancelled." }),
    "2 files linked, then cancelled.",
  ],
  [
    "failed with no summary",
    jobStatus("failed", { error: "Whisparr stopped answering." }),
    "Whisparr stopped answering.",
  ],
  [
    "left files unlinked",
    jobStatus("completed", { summary: "No files were linked.", entitiesRefused: 1 }),
    "No files were linked.",
  ],
])("a job started by Monitor that %s says so", async (_named, status, sentence) => {
  const user = userEvent.setup();
  answers.change = () => monitoringView({ monitored: true, scope: "allScenes", jobId: "job-1" });
  onRoute("GET", "job-status/job-1", status);
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_ALL_SCENES }));
  await confirm(SCOPE_ALL_SCENES, user);

  await waitFor(() => {
    expect(notices()).toEqual([sentence]);
  });
});

test("a job started by Monitor that succeeds leaves the line about the change", async () => {
  const user = userEvent.setup();
  answers.change = () => monitoringView({ monitored: true, scope: "allScenes", jobId: "job-1" });
  onRoute("GET", "job-status/job-1", jobStatus("completed", { summary: "2 files linked." }));
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_ALL_SCENES }));
  await confirm(SCOPE_ALL_SCENES, user);

  // The read after the answer, and the one after the job ended.
  await waitFor(() => {
    expect(reads()).toBe(3);
  });
  expect(notices()).toEqual(["Monitored: all scenes."]);
});

test.each([
  ["a failure", () => Promise.reject(new Error("nothing answered")), NOT_FINISHED],
  ["a refused action", () => DECLINED, REFUSED],
])("%s notice appears exactly once whichever way the menu is", async (_named, answer, sentence) => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = answer;
  render(studio(1));

  await pressReflectOwned(user);
  await waitFor(() => {
    expect(notices()).toEqual([sentence]);
  });

  // The notice stands outside the subtree inside the host's clipping hero.
  expect(screen.queryByRole("menu")).toBeNull();
  expect(control().parentElement?.contains(noticeRegion())).toBe(false);

  await user.click(control());

  // With the menu open the notice sits in the menu's own panel, above the rows and outside the
  // menu role, so a panel taller than the window does not scroll it out of sight.
  expect(notices()).toEqual([sentence]);
  const notice = noticeRegion();
  const menu = screen.getByRole("menu");
  expect(menu.contains(notice)).toBe(false);
  expect(notice.parentElement).toBe(menu.parentElement);
  expect(menu.compareDocumentPosition(notice) & Node.DOCUMENT_POSITION_PRECEDING).toBeGreaterThan(
    0,
  );
  expect(document.body.textContent.split(sentence)).toHaveLength(2);
});

test.each([
  [
    "a press elsewhere on the page",
    (user: ReturnType<typeof userEvent.setup>) => user.click(document.body),
  ],
  ["Escape", (user: ReturnType<typeof userEvent.setup>) => user.keyboard("{Escape}")],
])("the notice beneath the closed control goes at %s", async (_named, dismiss) => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => DECLINED;
  render(studio(1));
  await pressReflectOwned(user);
  await waitFor(() => {
    expect(notices()).toEqual([REFUSED]);
  });

  await dismiss(user);

  expect(notices()).toEqual([]);
});

test("a dismissed notice stands again when a later press comes to the same sentence", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => DECLINED;
  render(studio(1));
  await pressReflectOwned(user);
  await waitFor(() => {
    expect(notices()).toEqual([REFUSED]);
  });
  await user.click(document.body);
  expect(notices()).toEqual([]);

  await pressReflectOwned(user);

  await waitFor(() => {
    expect(notices()).toEqual([REFUSED]);
  });
});

test("a job that stops after its running notice was dismissed still says so", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  let state: BulkJobState = "running";
  onRoute("GET", "job-status/job-1", () => jobStatus(state));
  render(studio(1));
  await pressReflectOwned(user);
  await waitFor(() => {
    expect(notices()).toEqual([
      "The job is running. Its result will be in Settings → Operations → Jobs.",
    ]);
  });

  await user.click(document.body);
  expect(notices()).toEqual([]);
  state = "cancelled";

  await waitFor(
    () => {
      expect(notices()).toEqual(["The job was cancelled."]);
    },
    { timeout: 5_000 },
  );
});

test("nothing pressed at all leaves no notice anywhere in the document", async () => {
  answers.read = () => monitoringView({ monitored: true });
  render(studio(1));
  await answered();

  expect(notices()).toEqual([]);
});

// The page can move the control with no scroll and no resize, such as when an image above it loads.
test("an outcome is drawn beneath the control where it is now, not where it was at first", async () => {
  const user = userEvent.setup();
  answers.change = () => monitoringView({ monitored: true, scope: "futureScenes" });
  render(studio(1));
  await openMenu(user);
  control().getBoundingClientRect = () => new DOMRect(400, 300, 40, 40);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);
  await screen.findByText("Monitored: new releases.");

  expect(noticeRegion().parentElement?.style.top).toBe("344px");
});
