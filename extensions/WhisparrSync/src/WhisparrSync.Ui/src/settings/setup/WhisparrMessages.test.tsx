// @vitest-environment jsdom
import { expect, test } from "vitest";
import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, onRoute, type RouteAnswer } from "../../common/lib/testHost";
import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { WhisparrMessages } from "./WhisparrMessages";

function mount(answered: RouteAnswer<"GET", "whisparr-health">): void {
  onRoute("GET", "whisparr-health", answered);
  render(withQueryClient(<WhisparrMessages whisparrBase="http://whisparr:6969" />));
}

test("the line counts what Whisparr reports, and opens to each message with its page", async () => {
  mount({
    outcome: "read",
    messages: [
      {
        level: "warning",
        message: "Indexers unavailable due to failures: Example",
        wikiUrl:
          "https://wiki.servarr.com/whisparr/system#indexers-are-unavailable-due-to-failures",
      },
      { level: "error", message: "Unable to communicate with SABnzbd.", wikiUrl: null },
    ],
  });

  const line = await screen.findByRole("button", { name: "Whisparr reports 2 messages" });
  expect(screen.queryByRole("listitem")).toBeNull();
  await userEvent.click(line);

  expect(
    screen.getByText("Whisparr reports these about itself. Setup does not need them."),
  ).toBeDefined();
  const items = screen.getAllByRole("listitem");
  expect(items.map((item) => item.textContent)).toEqual([
    "Indexers unavailable due to failures: Example Wiki",
    "Unable to communicate with SABnzbd.",
  ]);
  expect(
    screen.getByRole("link", { name: /^Wiki: Indexers unavailable/ }).getAttribute("href"),
  ).toBe("https://wiki.servarr.com/whisparr/system#indexers-are-unavailable-due-to-failures");
});

test("an account that gets no text is told how many messages there are and where to read them", async () => {
  mount({ outcome: "read", messages: [{ level: "error", message: null, wikiUrl: null }] });

  await userEvent.click(await screen.findByRole("button", { name: "Whisparr reports 1 message" }));

  expect(screen.queryByRole("list")).toBeNull();
  expect(screen.getByRole("link", { name: /System → Status/ })).toBeDefined();
});

test.each([
  ["error", true],
  ["warning", true],
  ["notice", false],
] as const)("one %s is one message, and its line has a warning mark: %s", async (level, marked) => {
  mount({ outcome: "read", messages: [{ level, message: "No root folder.", wikiUrl: null }] });

  const line = await screen.findByRole("button", { name: "Whisparr reports 1 message" });
  expect(line.querySelector(".lucide-triangle-alert") !== null).toBe(marked);
});

test("a later read that failed is said beside the closed line", async () => {
  const client = createTestQueryClient();
  onRoute("GET", "whisparr-health", {
    outcome: "read",
    messages: [{ level: "error", message: "No root folder.", wikiUrl: null }],
  });
  render(withQueryClient(<WhisparrMessages whisparrBase="http://whisparr:6969" />, client));
  await screen.findByRole("button", { name: "Whisparr reports 1 message" });

  onRoute("GET", "whisparr-health", errorAnswer(500));
  await act(() => client.refetchQueries());

  expect(
    await screen.findByText("Cove could not read this again. These are the last values it read."),
  ).toBeDefined();
  expect(
    screen.getByRole("button", { name: "Whisparr reports 1 message", expanded: false }),
  ).toBeDefined();
});

test.each<[string, RouteAnswer<"GET", "whisparr-health">]>([
  ["Whisparr gave no list", { outcome: "didNotReachWhisparr", messages: [] }],
  ["the route failed", errorAnswer(500)],
])(
  "a read that produced no list is not shown as a healthy instance, and Try again reads again: %s",
  async (_, reply) => {
    const user = userEvent.setup();
    mount(reply);

    expect(
      await screen.findByText("Cove could not read the messages from Whisparr."),
    ).not.toBeNull();
    await user.click(screen.getByRole("button", { name: "Try again" }));

    expect(callsTo("GET", "whisparr-health")).toHaveLength(2);
  },
);
