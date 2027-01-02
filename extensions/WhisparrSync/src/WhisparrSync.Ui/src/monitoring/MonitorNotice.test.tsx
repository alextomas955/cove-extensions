// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, neverAnswers, onRoute } from "../common/lib/testHost";
import { jobStatus, monitoringView } from "../common/lib/testAnswers";
import { SCOPE_FUTURE_SCENES } from "../common/ui/copy";
import type { FollowedJob } from "../common/lib/run";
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
  openMenu,
  pressSync,
} from "./testMonitorControl";

beforeEach(answerEntityRoutes);

afterEach(() => {
  vi.restoreAllMocks();
});

test("while Whisparr has not answered a press, a line under the closed menu says Cove is waiting", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = neverAnswers;
  render(studio(1));

  await pressSync(user);

  expect(screen.queryByRole("menu")).toBeNull();
  expect(notices()).toEqual(["Cove is waiting for Whisparr."]);
});

test("an action the server answered and refused states the reason, until the next gesture", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => DECLINED;
  render(studio(1));

  await pressSync(user);

  await waitFor(() => expect(notices()).toEqual([REFUSED]));
  expect(posted()).toEqual(["entity/studio/1/sync-scenes"]);

  answers.job = () => STARTED;
  onRoute("GET", "/api/jobs/job-1", jobStatus("running"));
  await pressSync(user);

  await waitFor(() =>
    expect(notices()).toEqual([
      "The job is running. Its result will be in Settings → Operations → Jobs.",
    ]),
  );
});

test.each([
  ["a failure", () => Promise.reject(new Error("nothing answered")), NOT_FINISHED],
  ["a refused action", () => DECLINED, REFUSED],
])("%s notice appears exactly once whichever way the menu is", async (_named, answer, sentence) => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = answer;
  render(studio(1));

  await pressSync(user);
  await waitFor(() => expect(notices()).toEqual([sentence]));

  expect(screen.queryByRole("menu")).toBeNull();
  expect(control().parentElement?.contains(noticeRegion())).toBe(false);

  await user.click(control());

  // Above the rows and outside the menu role, so a panel taller than the window keeps it in sight.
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
  await pressSync(user);
  await waitFor(() => expect(notices()).toEqual([REFUSED]));

  await dismiss(user);

  expect(notices()).toEqual([]);
});

test("a press on the notice keeps it, so the link in it can be followed", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  onRoute("GET", "/api/jobs/job-1", jobStatus("running"));
  render(studio(1));
  await pressSync(user);
  const sentence = "The job is running. Its result will be in Settings → Operations → Jobs.";
  await waitFor(() => expect(notices()).toEqual([sentence]));

  await user.click(noticeRegion());

  expect(notices()).toEqual([sentence]);
});

test("a dismissed notice stands again when a later press comes to the same sentence", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => DECLINED;
  render(studio(1));
  await pressSync(user);
  await waitFor(() => expect(notices()).toEqual([REFUSED]));
  await user.click(document.body);
  expect(notices()).toEqual([]);

  await pressSync(user);

  await waitFor(() => expect(notices()).toEqual([REFUSED]));
});

test("a job that stops after its running notice was dismissed still says so", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  let state: FollowedJob["status"] = "running";
  onRoute("GET", "/api/jobs/job-1", () => jobStatus(state));
  render(studio(1));
  await pressSync(user);
  await waitFor(() =>
    expect(notices()).toEqual([
      "The job is running. Its result will be in Settings → Operations → Jobs.",
    ]),
  );

  await user.click(document.body);
  expect(notices()).toEqual([]);
  state = "cancelled";

  await waitFor(() => expect(notices()).toEqual(["The job was cancelled."]), { timeout: 5_000 });
});

test("a running sync states its part and how far that is, and then its result", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  let job = jobStatus("running", { subTask: "Adding scenes, 40 of 1,128." });
  onRoute("GET", "/api/jobs/job-1", () => job);
  render(studio(1));
  await pressSync(user);

  await waitFor(() =>
    expect(notices()).toEqual(["Adding scenes, 40 of 1,128. You can leave this page."]),
  );
  // The count is not read out at each change, and the part is.
  expect(screen.getByText("40 of 1,128").getAttribute("aria-live")).toBe("off");
  expect(screen.getByRole("status").getAttribute("aria-live")).toBe("polite");

  job = jobStatus("running", {
    subTask:
      "Waiting for Whisparr to finish reading this studio's scene list. This can take several minutes.",
  });
  await waitFor(
    () =>
      expect(notices()).toEqual([
        "Waiting for Whisparr to finish reading this studio's scene list. This can take several minutes. You can leave this page.",
      ]),
    { timeout: 5_000 },
  );

  job = jobStatus("completed", { summary: "8 scenes added, 12 files linked." });
  await waitFor(() => expect(notices()).toEqual(["8 scenes added, 12 files linked."]), {
    timeout: 5_000,
  });
});

test("a dismissed count stays away when it goes on, and the result shows", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  // Its own job, because Cove still reads the unfinished jobs of the tests before, and this one counts reads.
  answers.job = () => ({ ...STARTED, jobId: "job-of-this-test" });
  let job = jobStatus("running", { subTask: "Adding scenes, 1 of 3." });
  onRoute("GET", "/api/jobs/job-of-this-test", () => job);
  render(studio(1));
  await pressSync(user);
  await waitFor(() =>
    expect(notices()).toEqual(["Adding scenes, 1 of 3. You can leave this page."]),
  );

  await user.click(document.body);
  job = jobStatus("running", { subTask: "Linking files, 2 of 3 scenes." });
  const asked = callsTo("GET", "/api/jobs/job-of-this-test").length;
  await waitFor(
    () => expect(callsTo("GET", "/api/jobs/job-of-this-test")).toHaveLength(asked + 1),
    {
      timeout: 5_000,
    },
  );
  await answered();
  expect(notices()).toEqual([]);

  job = jobStatus("completed", { summary: "3 scenes added." });
  await waitFor(() => expect(notices()).toEqual(["3 scenes added."]), { timeout: 5_000 });
});

// A screen reader announces a change to a region it already knows.
test("before any press the notice's region is there and states nothing", async () => {
  answers.read = () => monitoringView({ monitored: true });
  render(studio(1));
  await answered();

  expect(screen.getByRole("status").textContent).toBe("");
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
