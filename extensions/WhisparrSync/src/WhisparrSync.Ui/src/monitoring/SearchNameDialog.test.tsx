// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import type { RefusalKind } from "../wire";
import { callsTo, errorAnswer, onRoute, type RouteAnswer } from "../common/lib/testHost";
import { jobStatus, monitoringRefused, monitoringView, refusal } from "../common/lib/testAnswers";
import { answerSetup } from "../common/lib/testSetup";
import { RUN_IS_RUNNING } from "../common/ui/copy";
import {
  answered,
  answerEntityRoutes,
  answers,
  control,
  DECLINED,
  notices,
  openMenu,
  pressLinkFiles,
  reads,
  REFUSED,
  STARTED,
  studio,
} from "./testMonitorControl";

type Changed = RouteAnswer<"POST", "entity/studio/1/search-name">;

const NOT_SAVED =
  "The name was not saved, because Whisparr did not answer. Check that Whisparr is running, then select Save again.";

const dialog = () => within(screen.getByRole("dialog", { name: "Search name" }));
const field = () =>
  dialog().getByRole<HTMLInputElement>("textbox", { name: "Name that releases use" });
const button = (name: string) => dialog().getByRole<HTMLButtonElement>("button", { name });
const row = () => screen.getByRole("menuitem", { name: "Search name" });
const sent = () => callsTo("POST", "entity/studio/1/search-name").map((call) => call.body);

let change: () => Changed | Promise<Changed>;

function held(searchName: string): void {
  answers.read = () => monitoringView({ searchName });
}

function refusedWith(kind: RefusalKind): Changed {
  return { refusal: refusal(kind) };
}

beforeEach(() => {
  answerEntityRoutes();
  held("");
  onRoute("POST", "entity/studio/1/search-name", async ({ body }) => {
    const answer = await change();
    if ("refusal" in answer && answer.refusal.kind === "none") {
      held((body as { searchName: string }).searchName);
    }
    return answer;
  });
  change = () => ({ refusal: refusal("none") });
});

afterEach(() => {
  vi.useRealTimers();
});

async function openDialog(user: ReturnType<typeof userEvent.setup>): Promise<void> {
  render(studio(1));
  await openMenu(user);
  await user.click(row());
}

test("a name is typed, saved with Enter and stated, and the menu then shows it", async () => {
  const user = userEvent.setup();
  render(studio(1));
  await openMenu(user);
  expect(
    within(row()).getByText("Not set. Whisparr searches with the studio's own name."),
  ).toBeTruthy();
  await user.click(row());

  expect(screen.queryByRole("menu")).toBeNull();
  expect(document.activeElement).toBe(field());
  expect(
    dialog().getByRole("textbox", {
      description:
        "Whisparr then searches with this name instead of the studio's own name. Aliases are still used.",
    }),
  ).toBe(field());
  expect(button("Save").disabled).toBe(true);
  expect(dialog().queryByRole("button", { name: "Remove name" })).toBeNull();

  await user.keyboard("  Northwind Shorts {Enter}");

  await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  expect(sent()).toEqual([{ searchName: "Northwind Shorts" }]);
  expect(notices()).toEqual([
    "Search name saved: Northwind Shorts. To search with it now, select Search all monitored in the Whisparr menu.",
  ]);
  expect(document.activeElement).toBe(control());

  await openMenu(user);
  expect(
    await within(row()).findByText("Northwind Shorts, instead of the studio's own name."),
  ).toBeTruthy();
});

test("the name the studio has can be removed, and cannot be saved again unchanged", async () => {
  const user = userEvent.setup();
  held("Northwind Shorts");
  const answer = Promise.withResolvers<Changed>();
  change = () => answer.promise;
  await openDialog(user);

  expect(field().value).toBe("Northwind Shorts");
  expect(button("Save").disabled).toBe(true);
  await user.type(field(), " ");
  expect(button("Save").disabled).toBe(true);

  await user.click(button("Remove name"));

  expect(
    (await dialog().findByRole<HTMLButtonElement>("button", { name: "Removing..." })).disabled,
  ).toBe(true);
  expect(button("Save").disabled).toBe(true);
  expect(button("Cancel").disabled).toBe(true);
  answer.resolve({ refusal: refusal("none") });
  await waitFor(() =>
    expect(notices()).toEqual([
      "Search name removed. Whisparr searches with the studio's own name again.",
    ]),
  );
  expect(sent()).toEqual([{ searchName: "" }]);
  expect(screen.queryByRole("dialog")).toBeNull();
});

test("a name with no letter or number is not sent, and the next key takes the message away", async () => {
  const user = userEvent.setup();
  await openDialog(user);
  await user.type(field(), "- - -");

  await user.click(button("Save"));

  expect(field().getAttribute("aria-invalid")).toBe("true");
  expect(
    dialog().getByRole("textbox", {
      description: /^Type at least one letter or number\. Whisparr then searches/,
    }),
  ).toBe(field());
  expect(document.activeElement).toBe(field());
  expect(sent()).toEqual([]);

  await user.keyboard("7");
  expect(field().getAttribute("aria-invalid")).toBeNull();
  expect(dialog().queryByText("Type at least one letter or number.")).toBeNull();
});

test("a name that Whisparr did not answer for stays in the dialog, to be saved again", async () => {
  const user = userEvent.setup();
  const answer = Promise.withResolvers<Changed>();
  change = () => answer.promise;
  await openDialog(user);
  await user.type(field(), "Northwind Shorts");
  await user.click(button("Save"));

  expect(
    (await dialog().findByRole<HTMLButtonElement>("button", { name: "Saving..." })).disabled,
  ).toBe(true);
  expect(button("Cancel").disabled).toBe(true);
  expect(field().readOnly).toBe(true);

  answers.read = () => monitoringRefused("didNotReachWhisparr");
  answer.resolve(refusedWith("didNotReachWhisparr"));
  expect(await dialog().findByText(NOT_SAVED)).toBeTruthy();
  expect(field().value).toBe("Northwind Shorts");

  change = () => ({ refusal: refusal("none") });
  await user.click(button("Save"));
  await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  expect(sent()).toEqual([{ searchName: "Northwind Shorts" }, { searchName: "Northwind Shorts" }]);
});

test("a name that was not removed names the button to select again", async () => {
  const user = userEvent.setup();
  held("Northwind Shorts");
  change = () => refusedWith("didNotReachWhisparr");
  await openDialog(user);

  await user.click(button("Remove name"));

  expect(
    await dialog().findByText(
      "The name was not removed, because Whisparr did not answer. Check that Whisparr is running, then select Remove name again.",
    ),
  ).toBeTruthy();
});

test.each<[string, () => Changed, string]>([
  [
    "Whisparr refused it",
    () => refusedWith("instanceRefused"),
    "Whisparr refused the change. The reason is in Whisparr's System → Log Files.",
  ],
  [
    "Whisparr shows another name after it",
    () => refusedWith("instanceDidNotReportTheChange"),
    "Cove could not confirm the change in Whisparr. Reload the page.",
  ],
  [
    "the setup check could not reach Whisparr",
    () =>
      errorAnswer(409, {
        type: null,
        title: null,
        status: 409,
        detail: null,
        instance: null,
        code: "WHISPARR_UNREACHABLE",
        max: null,
      }),
    NOT_SAVED,
  ],
  [
    "Cove gave no usable answer",
    () => errorAnswer(500),
    "Cove could not finish the change. Try again.",
  ],
])("a change is stated as not made where %s, and only once", async (_why, answer, sentence) => {
  const user = userEvent.setup();
  answerSetup();
  change = answer;
  await openDialog(user);
  await user.type(field(), "Northwind Shorts{Enter}");

  expect(await dialog().findByText(sentence)).toBeTruthy();

  await user.click(button("Cancel"));
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(notices()).toEqual([]);
  expect(document.activeElement).toBe(control());
});

// The change can reach Whisparr although its answer does not reach Cove.
test("a name that only the read after the press shows is stated as saved", async () => {
  const user = userEvent.setup();
  change = () => {
    held("Northwind Shorts");
    return refusedWith("didNotReachWhisparr");
  };
  await openDialog(user);
  await user.type(field(), "Northwind Shorts{Enter}");

  await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  expect(notices()).toEqual([
    "Search name saved: Northwind Shorts. To search with it now, select Search all monitored in the Whisparr menu.",
  ]);
});

test("a late read that shows the name saved first does not close the dialog over another name", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
  change = () => {
    answers.read = () => monitoringRefused("didNotReachWhisparr");
    return refusedWith("didNotReachWhisparr");
  };
  await openDialog(user);
  await user.type(field(), "Northwind Shorts{Enter}");
  await dialog().findByText(NOT_SAVED);
  await user.clear(field());
  await user.type(field(), "Northwind Clips");

  held("Northwind Shorts");
  const before = reads();
  await act(() => vi.advanceTimersByTimeAsync(5_000));
  await waitFor(() => expect(reads()).toBe(before + 1));
  await answered();

  expect(field().value).toBe("Northwind Clips");
  expect(button("Save").disabled).toBe(false);
  await user.click(button("Cancel"));
  expect(notices()).toEqual([
    "Search name saved: Northwind Shorts. To search with it now, select Search all monitored in the Whisparr menu.",
  ]);
});

test.each([
  ["runs", STARTED, RUN_IS_RUNNING],
  ["was refused", DECLINED, REFUSED],
])("a dialog left with nothing sent keeps the line of a job that %s", async (_, job, line) => {
  const user = userEvent.setup();
  answers.job = () => job;
  onRoute("GET", "job-status/job-1", jobStatus("running"));
  render(studio(1));
  await pressLinkFiles(user);
  await waitFor(() => expect(notices()).toEqual([line]));
  await openMenu(user);
  await user.click(row());

  await user.click(button("Cancel"));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(notices()).toEqual([line]);
});

test("a tab in a copied name is sent as a space", async () => {
  const user = userEvent.setup();
  await openDialog(user);

  await user.paste("Northwind\tShorts\t");
  await user.keyboard("{Enter}");

  await waitFor(() => expect(sent()).toEqual([{ searchName: "Northwind Shorts" }]));
});

test("a dialog closed during the change leaves its result under the button", async () => {
  const user = userEvent.setup();
  const answer = Promise.withResolvers<Changed>();
  change = () => answer.promise;
  await openDialog(user);
  await user.type(field(), "Northwind Shorts{Enter}");
  await dialog().findByRole("button", { name: "Saving..." });

  await user.keyboard("{Escape}");

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(notices()).toEqual(["Cove is waiting for Whisparr."]);
  answer.resolve({ refusal: refusal("none") });
  await waitFor(() => expect(notices()[0]).toMatch(/^Search name saved: Northwind Shorts\./));
});

test("Tab stays in the dialog, and Escape closes it with nothing sent", async () => {
  const user = userEvent.setup();
  await openDialog(user);

  for (let press = 0; press < 5; press++) {
    await user.tab();
    expect(screen.getByRole("dialog").contains(document.activeElement)).toBe(true);
  }
  await user.keyboard("{Escape}");

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(sent()).toEqual([]);
  expect(notices()).toEqual([]);
});
