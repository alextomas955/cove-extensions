import { afterEach, beforeEach, expect, test, vi } from "vitest";

import type { LibraryCardReading, LibraryStatusView } from "../wire";
import { callsTo, type HostCall, hostCalls, onRoute, resetHost } from "../common/lib/testHost";
import { libraryStatus } from "../common/lib/testAnswers";
import type { Sent } from "../common/lib/testRoutes";

import { announceCardsChanged } from "../common/lib/cardsChanged";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const STATUS = "library/studio/status";

const { cardStatusOf, pageStatusOf, requestCardStatus, subscribeCardStatus } =
  await import("./cardStatusStore");

// Held so each test leaves the module-scope store empty.
let releases: (() => void)[] = [];

function register(coveId: number): void {
  releases.push(requestCardStatus("studio", coveId));
}

function idsSent(call: number): number[] {
  return (callsTo("POST", STATUS)[call].body as { coveIds: number[] }).coveIds;
}

// The generated client reads a reply across more microtask turns than a test can count, so the
// flush waits for the next task, by which every scripted reply has settled.
async function settle(): Promise<void> {
  await new Promise((resume) => setTimeout(resume, 0));
}

beforeEach(() => {
  resetHost();
});

afterEach(() => {
  for (const release of releases) release();
  releases = [];
});

function answering(view: Partial<Sent<LibraryStatusView>>): void {
  onRoute("POST", STATUS, libraryStatus({ kind: "studio", ...view }));
}

test("a card nobody registered has no reading, so the badges are silent until asked for", () => {
  expect(cardStatusOf("studio", 1).reading).toBeNull();
  expect(cardStatusOf("studio", 1).settled).toBe(false);
  expect(pageStatusOf("studio").registered).toBe(0);
});

test("a row carrying no reading answers null, which is a card with no badge", async () => {
  answering({ rows: [{ coveId: 1, reading: null }], refusal: "none" });

  register(1);
  await settle();

  expect(cardStatusOf("studio", 1).reading).toBeNull();
  expect(
    cardStatusOf("studio", 1).settled,
    "the read answered and the card still reads as loading",
  ).toBe(true);
});

test("a row carrying a reading answers it unchanged", async () => {
  const reading: Sent<LibraryCardReading> = { state: "monitored", inLibrary: null };
  answering({ rows: [{ coveId: 2, reading }], refusal: "none" });

  register(2);
  await settle();

  expect(cardStatusOf("studio", 2).reading).toEqual(reading);
});

test("one request carries every card registered in the same tick", async () => {
  answering({
    rows: [
      { coveId: 3, reading: { state: "notAdded", inLibrary: null } },
      { coveId: 4, reading: null },
    ],
    refusal: "none",
  });

  register(3);
  register(4);
  await settle();

  expect(hostCalls, "two cards on one page cost two requests").toHaveLength(1);
  expect(pageStatusOf("studio").registered).toBe(2);

  const [sent] = hostCalls;
  expect(sent.route).toBe(STATUS);
  expect(sent.method).toBe("POST");
  expect(sent.body).toEqual({ coveIds: [3, 4] });
});

test("the page's own reason is readable with no card carrying one", async () => {
  answering({ rows: [{ coveId: 5, reading: null }], refusal: "instanceUnreachable" });

  let told = 0;
  const unsubscribe = subscribeCardStatus(() => {
    told += 1;
  });

  register(5);
  await settle();

  expect(pageStatusOf("studio").refusal).toBe("instanceUnreachable");
  expect(
    cardStatusOf("studio", 5).reading,
    "the reason reached a card as well as the page",
  ).toBeNull();
  expect(told, "the reason arrived and nothing was told about it").toBeGreaterThan(0);

  unsubscribe();
});

test("a request that never answered is stated on the page rather than left silent", async () => {
  onRoute("POST", STATUS, () => Promise.reject(new Error("the route refused the body")));

  let told = 0;
  const unsubscribe = subscribeCardStatus(() => {
    told += 1;
  });

  register(6);
  await settle();

  expect(
    pageStatusOf("studio").refusal,
    "a failed request left the page with no reason at all",
  ).toBe("statusCouldNotBeRead");
  expect(cardStatusOf("studio", 6).reading, "a failed request left a reading behind").toBeNull();
  expect(cardStatusOf("studio", 6).settled).toBe(true);
  expect(told, "the failure arrived and nothing was told about it").toBeGreaterThan(0);

  unsubscribe();
});

test("a retry that failed states its own reason rather than the one before it", async () => {
  answering({ rows: [{ coveId: 7, reading: null }], refusal: "instanceUnreachable" });
  register(7);
  await settle();
  expect(pageStatusOf("studio").refusal).toBe("instanceUnreachable");

  // The card that read leaves the screen, so the reason describes nothing still on it.
  for (const release of releases) release();
  releases = [];

  onRoute("POST", STATUS, () => Promise.reject(new Error("Cove answered nothing")));
  register(8);
  await settle();

  expect(
    pageStatusOf("studio").refusal,
    "the page kept stating the reason from the batch before it",
  ).toBe("statusCouldNotBeRead");
});

test("a page whose cards all answered states no reason after a page that failed", async () => {
  onRoute("POST", STATUS, () => Promise.reject(new Error("nothing answered")));
  register(500);
  await settle();
  expect(pageStatusOf("studio").refusal).toBe("statusCouldNotBeRead");

  // The reader turned the page, so every card the failed read covered left the screen.
  for (const release of releases) release();
  releases = [];

  answering({
    rows: [{ coveId: 501, reading: { state: "monitored", inLibrary: null } }],
    refusal: "none",
  });
  register(501);
  await settle();

  expect(cardStatusOf("studio", 501).reading).not.toBeNull();
  expect(pageStatusOf("studio").refusal, "the new page carried the previous page's reason").toBe(
    "none",
  );
});

// The route answers `perPage` cards and says there is more. How many one page holds is the route's
// own figure, so this fake is what decides it.
function truncatingAt(perPage: number, refusal: LibraryStatusView["refusal"] = "none") {
  return (call: HostCall) => {
    const asked = (call.body as { coveIds: number[] }).coveIds;
    const answered = asked.slice(0, perPage);
    return libraryStatus({
      kind: "studio",
      rows: answered.map((coveId) => ({
        coveId,
        reading: { state: "monitored", inLibrary: null },
      })),
      refusal,
      moreNotAnswered: answered.length < asked.length,
    });
  };
}

test("a page holding more cards than one answer carries reaches every one of them", async () => {
  // A host page size above what the route answers for, which the list pages offer.
  const coveIds = Array.from({ length: 41 }, (_, index) => index + 100);
  onRoute("POST", STATUS, truncatingAt(40));

  for (const coveId of coveIds) register(coveId);
  await settle();

  expect(
    hostCalls,
    "the cards the route left unanswered were never asked about again",
  ).toHaveLength(2);

  // The store sends what it holds and never a page of its own, so the first body carries all of
  // them and the second only what came back with no row.
  expect(idsSent(0)).toEqual(coveIds);
  expect(idsSent(1)).toEqual([coveIds[40]]);

  const silent = coveIds.filter((coveId) => cardStatusOf("studio", coveId).reading === null);
  expect(silent, "a card the route did not answer for first time round drew no badge").toEqual([]);
  expect(pageStatusOf("studio").refusal, "a page whose every card answered stated a reason").toBe(
    "none",
  );
});

test("a reason the instance established is not displaced by a request that never answered", async () => {
  // One page, two requests, two reasons. The page states the first reason established; a reason
  // changing under the reader would say the page had been read twice.
  const coveIds = Array.from({ length: 41 }, (_, index) => index + 600);
  const first = truncatingAt(40, "instanceUnreachable");
  let sent = 0;
  onRoute("POST", STATUS, (call) => {
    sent += 1;
    return sent === 1 ? first(call) : Promise.reject(new Error("the route answered nothing"));
  });

  for (const coveId of coveIds) register(coveId);
  await settle();

  expect(hostCalls).toHaveLength(2);
  expect(
    pageStatusOf("studio").refusal,
    "the browser's own reason displaced the one the instance gave",
  ).toBe("instanceUnreachable");
});

test("a card that mounts while a failed page is still on screen leaves its reason standing", async () => {
  // Cove mounts a card on a scroll, so a card is asked about on its own while the cards of a
  // request that never answered are still on screen.
  const coveIds = Array.from({ length: 41 }, (_, index) => index + 300);
  onRoute("POST", STATUS, () => Promise.reject(new Error("the route answered nothing")));

  for (const coveId of coveIds) register(coveId);
  await settle();
  expect(pageStatusOf("studio").refusal, "the failed request established no reason to hold").toBe(
    "statusCouldNotBeRead",
  );

  onRoute("POST", STATUS, truncatingAt(40));
  register(341);
  await settle();

  expect(
    cardStatusOf("studio", 341).reading,
    "the card that mounted was not asked about on its own",
  ).not.toBeNull();
  expect(
    coveIds.filter((coveId) => cardStatusOf("studio", coveId).reading !== null),
    "a card the failed request covered drew a badge after all",
  ).toEqual([]);
  expect(
    pageStatusOf("studio").refusal,
    "the card that mounted mid-read took away the reason the page had established",
  ).toBe("statusCouldNotBeRead");
});

test("a change to cards on another page leaves this page's reason standing", async () => {
  answering({ rows: [], refusal: "instanceUnreachable" });
  register(700);
  await settle();

  announceCardsChanged("studio", [900]);
  await settle();

  expect(pageStatusOf("studio").refusal).toBe("instanceUnreachable");
  expect(callsTo("POST", STATUS)).toHaveLength(1);
});

test("a change to one card of a page that could not be read has the whole page read again", async () => {
  answering({ rows: [], refusal: "instanceUnreachable" });
  register(710);
  register(711);
  await settle();

  onRoute("POST", STATUS, truncatingAt(40));
  announceCardsChanged("studio", [710]);
  await settle();

  expect(pageStatusOf("studio").refusal).toBe("none");
  expect(cardStatusOf("studio", 710).reading).not.toBeNull();
  expect(cardStatusOf("studio", 711).reading).not.toBeNull();
});
