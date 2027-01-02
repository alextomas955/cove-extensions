// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { errorAnswer, hostCalls, onRoute } from "../common/lib/testHost";
import {
  FULL_ACCESS,
  libraryStatus,
  permissionDenial,
  SETUP_READY,
  setupFailing,
} from "../common/lib/testAnswers";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { answerSetup, answerSetupReadAgain } from "../common/lib/testSetup";
import { NOT_LINKED_MARKER } from "../common/ui/stateVocabulary";
import { STATE_MONITORED, STATE_NOT_ADDED, TRY_AGAIN, WHISPARR_LOGO_NAME } from "../common/ui/copy";
import { WhisparrStudioCardBadge } from "./CardStatusBadge";
import { requestCardStatus } from "./cardStatusStore";
import { WhisparrStudioLibraryRow, WhisparrVideoLibraryRow } from "./LibraryStatusRow";
import { libraryStatusOn, toggleLibraryStatus } from "./libraryToggleStore";
import { CHECKING_WHISPARR } from "./libraryCopy";
import {
  announced,
  rowText,
  showBadges,
  answered,
  idsIn,
  pageOf,
  showCards,
  answering,
} from "./testLibraryRow";

afterEach(() => {
  if (libraryStatusOn()) toggleLibraryStatus();
});

function noticeText(title: string): string {
  return screen.getByRole("region", { name: title }).textContent;
}

test("a list page of 40 cards sends nothing while the status is off, and one request once it is on", async () => {
  await pageOf(Array.from({ length: 40 }, () => ({ state: "monitored", inLibrary: false })));
  // The coalescer sends in the tick after a registration, so a request would have been sent by now.
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve));
  });
  expect(hostCalls).toHaveLength(0);

  const ids = Array.from({ length: 40 }, (_, index) => index + 1);
  act(toggleLibraryStatus);
  await answered("video", ids);

  expect(hostCalls).toHaveLength(1);
  expect(idsIn(hostCalls[0])).toEqual(ids);
  expect(rowText()).toContain(`40${STATE_MONITORED}`);
});

test("the row is absent until a reader asks for the status", async () => {
  await pageOf([{ state: "monitored", inLibrary: false }]);
  // Registered in the same tick as the page, so a registration from its card would fold into this
  // request.
  let release = (): void => undefined;
  act(() => {
    release = requestCardStatus("video", 99);
  });

  await waitFor(() => expect(hostCalls).toHaveLength(1));
  expect(idsIn(hostCalls[0])).toEqual([99]);
  expect(announced()).toBe("");
  expect(screen.queryByText(WHISPARR_LOGO_NAME)).toBeNull();
  release();
});

// The server answers an unreached page either way: no card named, or every card of unknown status.
test.each([
  ["no card named", [null, null]],
  [
    "every card unknown",
    [
      { state: "statusUnknown", inLibrary: null },
      { state: "statusUnknown", inLibrary: null },
    ],
  ],
] as const)(
  "a page Whisparr could not be reached for states that on the row in place of figures, %s",
  async (_named, readings) => {
    showBadges();

    await pageOf([...readings], "instanceUnreachable");

    expect(noticeText("Cove could not reach Whisparr")).toBe(
      `Cove could not reach WhisparrCheck that Whisparr is running.${TRY_AGAIN}`,
    );
    expect(screen.queryByRole("heading", { name: WHISPARR_LOGO_NAME })).toBeNull();
    expect(announced()).toBe("Cove could not reach Whisparr. Check that Whisparr is running.");
  },
);

// Whisparr writes nothing in its log for a key it refuses, and reading again meets the same key.
test.each([
  [
    "keyRejected",
    "Whisparr refused the API key",
    "Copy the key from Whisparr's Settings → General into Settings → Extensions → Whisparr Sync.",
    0,
  ],
  [
    "instanceRefused",
    "Whisparr refused the request",
    "The reason is in Whisparr's System → Log Files.",
    1,
  ],
] as const)(
  "a page Whisparr refused says what to look at, %s",
  async (refusal, title, body, tryAgain) => {
    showBadges();

    await pageOf([null], refusal);

    expect(noticeText(title)).toContain(body);
    expect(screen.queryAllByRole("button", { name: TRY_AGAIN })).toHaveLength(tryAgain);
  },
);

test.each([
  [
    "notConfigured",
    "Whisparr is not connected",
    "Connect it in Settings → Extensions → Whisparr Sync.",
  ],
  [
    "versionTooOld",
    "Whisparr is too old for Whisparr Sync",
    "Update Whisparr to the latest version.",
  ],
] as const)("a page with no usable Whisparr says why, %s", async (reason, title, body) => {
  answerSetup(setupFailing({ kind: "connection", reason }));
  showBadges();

  await pageOf([null], "noInstanceConnected");

  await screen.findByRole("region", { name: title });
  expect(noticeText(title)).toBe(`${title}${body}`);
  expect(announced()).toBe(`${title}. ${body}`);
});

// While the server holds a setup reading that found Whisparr unreachable, it answers every card
// read from it and sends nothing to Whisparr, so the setup is read again first.
test("a page Whisparr could not be reached for is read again from the row once Whisparr is back", async () => {
  const user = userEvent.setup();
  onRoute("GET", "access", FULL_ACCESS);
  showBadges();
  await pageOf([null, null], "instanceUnreachable");

  answerSetupReadAgain();
  answering([
    { state: "monitored", inLibrary: false },
    { state: "notAdded", inLibrary: false },
  ]);
  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  await waitFor(() => expect(rowText()).toContain(`1${STATE_MONITORED}`));
  expect(rowText()).toContain(`1${STATE_NOT_ADDED}`);
  const reads = hostCalls.filter((call) => call.route !== "access");
  expect(reads.map((call) => `${call.method} ${call.route}`)).toEqual([
    "POST library/video/status",
    "POST setup/read-again",
    "POST library/video/status",
  ]);
  expect(idsIn(reads[2])).toEqual([1, 2]);
});

// The cards ask as they are shown, before the setup has been read again, and are answered from the
// old reading.
test("a page hidden and shown while its Try again waits for the setup is read again after the answer", async () => {
  const user = userEvent.setup();
  onRoute("GET", "access", FULL_ACCESS);
  showBadges();
  await pageOf([null], "instanceUnreachable");
  const setup = Promise.withResolvers<typeof SETUP_READY>();
  onRoute("POST", "setup/read-again", () => setup.promise);
  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  act(toggleLibraryStatus);
  act(toggleLibraryStatus);
  await answered("video", [1]);
  expect(noticeText("Cove could not reach Whisparr")).toBeTruthy();

  answering([{ state: "monitored", inLibrary: false }]);
  setup.resolve(SETUP_READY);

  await waitFor(() => expect(rowText()).toContain(`1${STATE_MONITORED}`));
  expect(screen.queryByRole("region")).toBeNull();
});

test("a page whose status request failed says so on the row and offers to read it again", async () => {
  const user = userEvent.setup();
  showBadges();
  onRoute("POST", "library/video/status", () => Promise.reject(new Error("nothing answered")));
  await showCards([1]);

  expect(noticeText("Cove could not read the Whisparr status")).toBe(
    `Cove could not read the Whisparr status${TRY_AGAIN}`,
  );

  answerSetupReadAgain();
  answering([{ state: "monitored", inLibrary: false }]);
  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  await waitFor(() => expect(rowText()).toContain(`1${STATE_MONITORED}`));
});

test("a page read only in part states why above its figures, and blames no ID for the rest", async () => {
  const user = userEvent.setup();
  showBadges();
  onRoute("POST", "library/video/status", (call) =>
    idsIn(call).includes(1)
      ? libraryStatus({
          rows: [{ coveId: 1, reading: { state: "monitored", inLibrary: false } }],
          moreNotAnswered: true,
          source: "stashDb",
        })
      : Promise.reject(new Error("nothing answered")),
  );
  await showCards([1, 2]);

  expect(rowText()).toContain(`1${STATE_MONITORED}`);
  expect(rowText()).not.toContain(NOT_LINKED_MARKER.label);
  const notice = screen.getByRole("region", { name: "Cove could not read the Whisparr status" });
  const heading = screen.getByRole("heading", { name: WHISPARR_LOGO_NAME });
  expect(
    notice.compareDocumentPosition(heading) & Node.DOCUMENT_POSITION_FOLLOWING,
    "the reason stands above the figures",
  ).toBeGreaterThan(0);
  expect(announced()).toContain("Cove could not read the Whisparr status.");

  answerSetupReadAgain();
  answering([
    { state: "monitored", inLibrary: false },
    { state: "notAdded", inLibrary: false },
  ]);
  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  await waitFor(() => expect(rowText()).toContain(`1${STATE_NOT_ADDED}`));
  expect(screen.queryByRole("region")).toBeNull();
});

test("a page Whisparr stopped answering part way through counts no card as Unknown", async () => {
  showBadges();

  await pageOf(
    [
      { state: "monitored", inLibrary: false },
      { state: "statusUnknown", inLibrary: null },
    ],
    "instanceUnreachable",
  );

  expect(rowText()).toContain(`1${STATE_MONITORED}`);
  expect(screen.getByRole("region", { name: "Cove could not reach Whisparr" })).toBeDefined();
  expect(rowText()).not.toContain("Unknown");
});

// Reading again needs the same permission the refused read needed, so it would be refused too.
test("a page whose status read was refused for want of the Videos view permission says so and offers nothing to press", async () => {
  showBadges();
  onRoute("POST", "library/video/status", errorAnswer(403, permissionDenial("videos.read")));
  await showCards([1]);

  const sentence = "You need the Videos view permission to see the Whisparr status.";
  expect(rowText()).toBe(`Whisparr${sentence}`);
  expect(screen.queryByRole("region")).toBeNull();
  expect(announced()).toBe(sentence);
  expect(screen.queryByRole("button", { name: TRY_AGAIN })).toBeNull();
});

test.each([
  [true, 1],
  [false, 0],
])(
  "a page refused because nothing is connected links the settings tab only for an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    onRoute("GET", "access", {
      canChangeWhisparr: true,
      canConfigure: true,
      canOpenSettings,
      canEditVideos: true,
    });
    showBadges();

    await pageOf([null, null], "noInstanceConnected");

    expect(noticeText("Whisparr is not connected")).toBe(
      "Whisparr is not connectedConnect it in Settings → Extensions → Whisparr Sync.",
    );
    await waitFor(() =>
      expect(
        screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
      ).toHaveLength(links),
    );
  },
);

test("a refused page left behind does not hide another kind's Not linked page", async () => {
  showBadges();
  await pageOf([null], "noInstanceConnected");
  cleanup();

  onRoute("POST", "library/studio/status", (call) =>
    libraryStatus({
      kind: "studio",
      rows: idsIn(call).map((coveId) => ({ coveId, reading: null })),
      source: "stashDb",
    }),
  );
  render(
    withQueryClient(
      <div>
        <WhisparrStudioLibraryRow totalCount={2} isLoading={false} />
        <WhisparrStudioCardBadge studio={{ id: 1 }} />
        <WhisparrStudioCardBadge studio={{ id: 2 }} />
      </div>,
    ),
  );
  await answered("studio", [1, 2]);

  expect(rowText()).toContain(`2${NOT_LINKED_MARKER.label}`);
  expect(screen.getAllByText(NOT_LINKED_MARKER.label)).toHaveLength(3);
});

// Cove mounts a card slot in its grid display mode only.
test("a display mode that mounts no card says on the row where the status shows", async () => {
  showBadges();

  render(withQueryClient(<WhisparrVideoLibraryRow totalCount={4} isLoading={false} />));

  const sentence = "Select Grid to see Whisparr status on the cards.";
  await waitFor(() => expect(rowText()).toBe(`${WHISPARR_LOGO_NAME}${sentence}`));
  expect(announced()).toBe(sentence);
});

test("the row says it is checking while Cove still loads the page", () => {
  showBadges();

  render(withQueryClient(<WhisparrVideoLibraryRow totalCount={0} isLoading />));

  expect(rowText()).toBe(`Whisparr${CHECKING_WHISPARR}`);
});

// A filter that matched nothing registers no card either, and there Grid may already be showing.
test("a page with no cards draws no row", async () => {
  showBadges();

  render(withQueryClient(<WhisparrVideoLibraryRow totalCount={0} isLoading={false} />));
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve));
  });

  expect(screen.queryByText(WHISPARR_LOGO_NAME)).toBeNull();
  expect(announced()).toBe("");
});

// A group can hold only images, whose cards show no status in Grid mode either.
test("a group with no status on its cards says where the status shows, not to select Grid", async () => {
  showBadges();

  render(withQueryClient(<WhisparrVideoLibraryRow totalCount={4} listKey="groupitems" />));

  const sentence = "Whisparr status shows only on video cards in Grid.";
  await waitFor(() => expect(rowText()).toBe(`${WHISPARR_LOGO_NAME}${sentence}`));
  expect(announced()).toBe(sentence);
});
