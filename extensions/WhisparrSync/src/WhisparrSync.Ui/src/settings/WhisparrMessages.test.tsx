// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import type { WhisparrHealthView } from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { WhisparrMessages } = await import("./WhisparrMessages");

beforeEach(() => {
  resetHost();
});

afterEach(cleanup);

function mount(answered: WhisparrHealthView | (() => Promise<Response>)): void {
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

  const line = await screen.findByRole("button", { name: "Whisparr reports 2 problems" });
  expect(screen.queryByRole("listitem")).toBeNull();
  await userEvent.click(line);

  const items = screen.getAllByRole("listitem");
  expect(items.map((item) => item.textContent)).toEqual([
    "Indexers unavailable due to failures: Example Wiki",
    "Unable to communicate with SABnzbd.",
  ]);
  expect(
    screen.getByRole("link", { name: /^Wiki: Indexers unavailable/ }).getAttribute("href"),
  ).toBe("https://wiki.servarr.com/whisparr/system#indexers-are-unavailable-due-to-failures");
});

test("one message is one problem", async () => {
  mount({
    outcome: "read",
    messages: [{ level: "error", message: "No root folder.", wikiUrl: null }],
  });

  expect(await screen.findByRole("button", { name: "Whisparr reports 1 problem" })).toBeDefined();
});

test.each([
  ["Whisparr gave no list", () => jsonResponse({ outcome: "didNotReachWhisparr", messages: [] })],
  ["the route failed", () => jsonResponse({}, 500)],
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
