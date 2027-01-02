// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, onRoute } from "../common/lib/testHost";
import {
  foundRelease,
  foundReleases,
  missingPage,
  noReleases,
  refusal,
  sceneDownload,
} from "../common/lib/testAnswers";
import type { FoundReleasesView } from "../wire";
import { advance, CARD, fakeClock, MISSING, NEIGHBOUR, tabOver } from "./testMissingTab";

vi.mock("@cove/runtime/components", () => import("./testCoveList"));

const ROUTE = `${MISSING}/${CARD.providerSceneId}` as const;
const FITS = foundRelease({
  title: "Harbor.Lane.24.05.17.A.Scene",
  match: "likely",
  facts: ["title", "studio"],
});

let held: FoundReleasesView;

const user = () => userEvent.setup({ advanceTimers: (ms) => vi.advanceTimersByTimeAsync(ms) });
const pageReads = () => callsTo("GET", MISSING).length;

async function open(opened = CARD) {
  tabOver(missingPage({ cards: [opened, NEIGHBOUR], catalogueSize: 2, providerName: "StashDB" }));
  const [card] = await screen.findAllByRole("article");
  await user().click(within(card).getAllByRole("button", { name: /^Choose a release for / })[0]);
  return within(await screen.findByRole("dialog", { name: "Choose a release" }));
}

beforeEach(() => {
  fakeClock();
  held = noReleases("none");
  onRoute("GET", `${ROUTE}/releases`, () => held);
});

afterEach(() => window.history.replaceState({}, "", "/"));

test("a scene that Whisparr does not have is added only when the user says so", async () => {
  onRoute("POST", `${ROUTE}/find-releases`, ({ query }) => {
    if (query.get("add") !== "true") return { refusal: refusal("whisparrHasNoEntryForScene") };
    held = foundReleases({ releases: [FITS] });
    return { refusal: refusal("none") };
  });
  const dialog = await open({ ...CARD, sceneUrl: "https://stashdb.org/scenes/card" });

  expect(
    dialog.getByRole("link", { name: `Open ${CARD.title} at StashDB` }).getAttribute("href"),
  ).toBe("https://stashdb.org/scenes/card");
  const box = within(
    await dialog.findByRole("region", { name: "Whisparr does not have this scene yet" }),
  );
  expect(callsTo("POST", `${ROUTE}/find-releases`).map(({ query }) => query.get("add"))).toEqual([
    null,
  ]);
  const before = pageReads();

  await user().click(box.getByRole("button", { name: "Add and search" }));
  expect(await dialog.findByRole("heading", { name: FITS.title })).toBeDefined();
  expect(pageReads()).toBe(before + 1);
});

test("a scene that the library may have names the video and warns in the question too", async () => {
  held = foundReleases({
    releases: [FITS],
    libraryMayHaveScene: true,
    ownedCopy: { videoId: 12, title: "My copy" },
  });
  const dialog = await open();

  const box = within(
    await dialog.findByRole("region", { name: "You may already have this scene" }),
  );
  const video = box.getByRole("link", { name: "My copy" });
  expect(video.getAttribute("href")).toBe("/video/12");
  expect(video.parentElement?.textContent).toBe(
    "My copy has the same file fingerprint, but no StashDB ID.",
  );

  await user().click(dialog.getByRole("button", { name: `Download ${FITS.title}` }));
  expect(
    within(screen.getByRole("dialog", { name: "Download this release" })).getByText(
      /A video in your library has the same file fingerprint, but no StashDB ID\.$/,
    ),
  ).toBeDefined();
});

test("after a release is sent the page is read until the card shows the download", async () => {
  held = foundReleases({ releases: [FITS] });
  onRoute("POST", `${ROUTE}/download-release`, () => {
    held = foundReleases({ releases: [{ ...FITS, sending: "sent" }] });
    return { outcome: "sent", refusal: "none", reason: null };
  });
  const dialog = await open();
  await user().click(await dialog.findByRole("button", { name: `Download ${FITS.title}` }));
  await user().click(
    within(screen.getByRole("dialog", { name: "Download this release" })).getByRole("button", {
      name: "Download",
    }),
  );
  expect(
    await dialog.findByText(
      "Whisparr sent it to the download client. The card shows the progress.",
    ),
  ).toBeDefined();

  onRoute(
    "GET",
    MISSING,
    missingPage({
      cards: [{ ...CARD, downloads: [sceneDownload()] }, NEIGHBOUR],
      catalogueSize: 2,
    }),
  );
  await advance(30_000);
  const [card] = screen.getAllByRole("article");
  expect(within(card).getByText("Downloading 45%")).toBeDefined();
  expect(within(card).queryByRole("button", { name: /^Choose a release/ })).toBeNull();

  // The control went away with the download, so the focus goes to its card.
  await user().keyboard("{Escape}");
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(card.contains(document.activeElement)).toBe(true);
});

test("a page of cards reads no releases by itself", async () => {
  tabOver(missingPage({ cards: [CARD, NEIGHBOUR], catalogueSize: 2 }));
  await screen.findAllByRole("article");
  await advance(60_000);

  expect(callsTo("GET", `${ROUTE}/releases`)).toEqual([]);
});
