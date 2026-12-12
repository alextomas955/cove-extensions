// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";

import { jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import type { WhisparrHealthView } from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { WhisparrHealthSection } = await import("./WhisparrHealthSection");

beforeEach(() => {
  resetHost();
});

afterEach(cleanup);

function mount(answered: WhisparrHealthView | (() => Promise<Response>)): void {
  onRoute("GET", "whisparr-health", answered);
  render(withQueryClient(<WhisparrHealthSection />));
}

test("each message Whisparr reports is listed, with a link to the page it names", async () => {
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

  const items = await screen.findAllByRole("listitem");
  expect(items.map((item) => item.textContent)).toEqual([
    "Indexers unavailable due to failures: ExampleWiki",
    "Unable to communicate with SABnzbd.",
  ]);
  expect(screen.getByRole("link", { name: "Wiki" }).getAttribute("href")).toBe(
    "https://wiki.servarr.com/whisparr/system#indexers-are-unavailable-due-to-failures",
  );
});

test("an instance reporting nothing says so in Whisparr's words", async () => {
  mount({ outcome: "read", messages: [] });

  expect(await screen.findByText("No issues with your configuration")).not.toBeNull();
});

test.each([
  ["Whisparr gave no list", () => jsonResponse({ outcome: "didNotReachWhisparr", messages: [] })],
  ["the route failed", () => jsonResponse({}, 500)],
])("a read that produced no list is not shown as a healthy instance: %s", async (_, reply) => {
  mount(reply);

  expect(
    await screen.findByText("Cove can't read Whisparr's health messages. Try again shortly."),
  ).not.toBeNull();
  expect(screen.queryByText("No issues with your configuration")).toBeNull();
});
