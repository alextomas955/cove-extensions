// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { SETUP_READY } from "../common/lib/testSetup";
import type { SetupCheckView, WhisparrHealthView, WhisparrSyncSettingsView } from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { SetupStatusSection } = await import("./SetupStatusSection");
const { useSetupCheck } = await import("./useSetupCheck");

const SETTINGS: WhisparrSyncSettingsView = {
  upgradeBehavior: "add",
  webAddress: "http://localhost:6969/",
  linkAfterScan: false,
  connection: {
    address: "http://whisparr:6969",
    keyIsSet: true,
    recordedVersion: "3.4.0.1500",
    versionVerifiedAtUtc: "2026-12-01T08:00:00Z",
    lastReachableAtUtc: "2026-12-01T08:50:00Z",
  },
};

function Status() {
  return (
    <SetupStatusSection
      setup={useSetupCheck()}
      settings={SETTINGS}
      now={Date.parse("2026-12-01T09:00:00Z")}
      webhookForm={null}
      folderPrompts={null}
    />
  );
}

beforeEach(() => {
  resetHost();
  onRoute("GET", "whisparr-health", { outcome: "read", messages: [] } satisfies WhisparrHealthView);
});

afterEach(cleanup);

// The connection passed, two Whisparr roots were compared and one agreed with no Cove library path,
// and the checks after it ran. Each sentence below is copied from the copy table, so a row drawn
// from the wrong reason reads differently.
const ONE_ROOT_OUTSIDE: SetupCheckView = {
  ready: false,
  checkedAtUtc: "2026-12-01T09:00:00Z",
  items: [
    { kind: "connection", state: "passed", subject: null, reason: null, agreement: null },
    { kind: "metadataSource", state: "passed", subject: null, reason: null, agreement: null },
    { kind: "rootFolders", state: "passed", subject: "/data/media", reason: null, agreement: null },
    {
      kind: "rootFolders",
      state: "failed",
      subject: "/mnt/other",
      reason: "rootNotInCoveLibrary",
      agreement: "nothingResolved",
    },
    { kind: "renaming", state: "failed", subject: null, reason: "renamingOn", agreement: null },
    { kind: "hardLinks", state: "passed", subject: null, reason: null, agreement: null },
    { kind: "libraryWritable", state: "passed", subject: "/data", reason: null, agreement: null },
    { kind: "callback", state: "failed", subject: null, reason: "notRegistered", agreement: null },
  ],
};

const UNREACHABLE: SetupCheckView = {
  ready: false,
  checkedAtUtc: "2026-12-01T09:00:00Z",
  items: [
    { kind: "connection", state: "failed", subject: null, reason: "unreachable", agreement: null },
    { kind: "metadataSource", state: "notRun", subject: null, reason: null, agreement: null },
  ],
};

// What fails or warns, each with the link to the Whisparr setting where there is one.
function outstanding(): string[] {
  return within(screen.getAllByRole("list")[0])
    .getAllByRole("listitem")
    .map((row) => row.textContent);
}

test("lists each check that failed with what to change, and puts the passed ones aside", async () => {
  onRoute("GET", "setup", ONE_ROOT_OUTSIDE);
  render(withQueryClient(<Status />));

  expect(await screen.findByText("3 setup checks failed")).toBeTruthy();
  expect(outstanding()).toEqual([
    "FailedRoot folder/mnt/other" +
      "Cove can't work out the path Whisparr uses for the library folder that holds this root folder. Enter it below. " +
      "Whisparr holds no file of the right size at any path Cove asked it about.",
    "FailedFile renaming" +
      'Whisparr renames the files it imports. In Whisparr\'s Media Management settings, turn off "Rename Scenes" and "Rename Movies". Then press "Check again".' +
      "Open this setting in Whisparr",
    "FailedImport webhook" +
      'Whisparr does not have the import webhook. Press "Register in Whisparr" below.',
  ]);
  expect(screen.getByRole("group").textContent).toBe(
    "5 checks passed" +
      "Whisparr connection" +
      "Metadata source" +
      "Root folder/data/media" +
      "Hard links" +
      "Library write access/data",
  );
  expect(
    screen.getByRole<HTMLAnchorElement>("link", { name: "Open this setting in Whisparr" }).href,
  ).toBe("http://localhost:6969/settings/mediamanagement");
});

test("a root that matched nothing while a library folder held no scanned video says how to go on", async () => {
  onRoute("GET", "setup", {
    ready: false,
    checkedAtUtc: "2026-12-01T09:00:00Z",
    items: [
      {
        kind: "rootFolders",
        state: "failed",
        subject: "/data/media",
        reason: "rootNotInCoveLibrary",
        agreement: "noFileToProbeWith",
      },
    ],
  } satisfies SetupCheckView);
  render(withQueryClient(<Status />));

  await screen.findAllByRole("list");
  expect(outstanding()).toEqual([
    "FailedRoot folder/data/media" +
      'No Cove library path matches this Whisparr root folder yet. Cove can check a library folder only once it holds a scanned video. If this root is one of Cove\'s library folders, put one video in it and scan the library. Then press "Check again".',
  ]);
});

// No library path's reading explains the root, so the page has no field to state a path in.
test("a root no library path holds says where to add it, and not to state a path", async () => {
  onRoute("GET", "setup", {
    ready: false,
    checkedAtUtc: "2026-12-01T09:00:00Z",
    items: [
      {
        kind: "rootFolders",
        state: "failed",
        subject: "/mnt/other",
        reason: "rootNotInCoveLibrary",
        agreement: null,
      },
    ],
  } satisfies SetupCheckView);
  render(withQueryClient(<Status />));

  await screen.findAllByRole("list");
  expect(outstanding()).toEqual([
    "FailedRoot folder/mnt/other" +
      'No Cove library path holds this Whisparr root folder. Add the folder as a library path in Cove under Settings → Library → Paths & Storage, or remove the root folder in Whisparr. Then press "Check again".',
  ]);
});

test("a warning row says what to change, and the setup still reads as set up", async () => {
  onRoute("GET", "setup", {
    ready: true,
    checkedAtUtc: "2026-12-01T09:00:00Z",
    items: [
      { kind: "connection", state: "passed", subject: null, reason: null, agreement: null },
      {
        kind: "metadataServer",
        state: "warning",
        subject: null,
        reason: "noMetadataServer",
        agreement: null,
      },
      {
        kind: "monitorNewItems",
        state: "warning",
        subject: null,
        reason: "monitorNewItemsOff",
        agreement: null,
      },
    ],
  } satisfies SetupCheckView);
  render(withQueryClient(<Status />));

  expect(await screen.findByText("Whisparr Sync is set up")).toBeTruthy();
  expect(outstanding()).toEqual([
    "WarningCove metadata server" +
      'Cove has no metadata server for the metadata source Whisparr uses. Without one, the scenes Whisparr imports reach Cove without their details. Add the server and its API key under Settings → Data Sources & Data → Metadata Servers. Then press "Check again".',
    "WarningMonitor New Items" +
      'Whisparr\'s "Monitor New Items" setting is off. Whisparr adds the new scenes it finds for a studio or performer you monitor, but does not monitor them, so it does not download them. In Whisparr, go to Settings → General and turn on "Monitor New Items". Then press "Check again".' +
      "Open this setting in Whisparr",
  ]);
});

test("a failed connection says when Whisparr last answered and how many checks did not run", async () => {
  onRoute("GET", "setup", UNREACHABLE);
  render(withQueryClient(<Status />));

  expect(await screen.findByText("1 setup check failed")).toBeTruthy();
  expect(outstanding()).toEqual([
    "FailedWhisparr connection" +
      "Cove can't reach Whisparr at the saved address. Check the address and that Whisparr is running." +
      "Whisparr last answered a connection test 10 min ago.",
  ]);
  expect(screen.getByText("1 check did not run, because an earlier check failed.")).toBeTruthy();
});

test("names the connected Whisparr and that it reports no issues once no check fails", async () => {
  onRoute("GET", "setup", SETUP_READY);
  render(withQueryClient(<Status />));

  expect(await screen.findByText("Whisparr Sync is set up")).toBeTruthy();
  expect(
    await screen.findByText(
      "Whisparr 3.4.0.1500 at http://whisparr:6969. Whisparr reports no issues.",
    ),
  ).toBeTruthy();
});

test("claims nothing about Whisparr's own issues when Cove could not read them", async () => {
  onRoute("GET", "setup", SETUP_READY);
  onRoute("GET", "whisparr-health", {
    outcome: "didNotReachWhisparr",
    messages: [],
  } satisfies WhisparrHealthView);
  render(withQueryClient(<Status />));

  expect(await screen.findByText("Whisparr 3.4.0.1500 at http://whisparr:6969.")).toBeTruthy();
  await waitFor(() => {
    expect(callsTo("GET", "whisparr-health")).toHaveLength(1);
  });
  expect(screen.queryByText(/Whisparr reports no issues/)).toBeNull();
});

test("Check again takes a fresh reading and shows it in place of the held one", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", UNREACHABLE);
  onRoute("POST", "setup/check", SETUP_READY);
  render(withQueryClient(<Status />));
  await screen.findAllByRole("list");

  await user.click(screen.getByRole("button", { name: "Check again" }));

  expect(await screen.findByText("Whisparr Sync is set up")).toBeTruthy();
  expect(callsTo("POST", "setup/check")).toHaveLength(1);
  // The fresh reading replaces the held one, so the list is not read a second time.
  expect(callsTo("GET", "setup")).toHaveLength(1);
  // The card also states what Whisparr's own health read answered, so that is read again.
  await waitFor(() => {
    expect(callsTo("GET", "whisparr-health")).toHaveLength(2);
  });
});

test("a Check again that failed says so and keeps the last result on screen", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", UNREACHABLE);
  onRoute("POST", "setup/check", () => jsonResponse({ title: "Internal Server Error" }, 500));
  render(withQueryClient(<Status />));
  await screen.findAllByRole("list");

  await user.click(screen.getByRole("button", { name: "Check again" }));

  expect(
    await screen.findByText("Cove couldn't run the checks again. This is the last result."),
  ).toBeTruthy();
  expect(outstanding()[0]).toContain("Failed");
});

test("a setup read that failed says the setup could not be checked", async () => {
  onRoute("GET", "setup", () => Promise.reject(new Error("nothing answered")));
  render(withQueryClient(<Status />));

  expect(
    await screen.findByText("Cove couldn't check the Whisparr Sync setup. Try again shortly."),
  ).toBeTruthy();
  expect(screen.queryByRole("list")).toBeNull();
});

// With no result on screen, a sentence about the last result would point at nothing.
test("a Check again that failed with no result on screen adds nothing about a last result", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", () => Promise.reject(new Error("nothing answered")));
  onRoute("POST", "setup/check", () => jsonResponse({ title: "Internal Server Error" }, 500));
  render(withQueryClient(<Status />));
  await screen.findByText("Cove couldn't check the Whisparr Sync setup. Try again shortly.");

  await user.click(screen.getByRole("button", { name: "Check again" }));

  // Settled once the control row is no longer busy.
  await waitFor(() => {
    expect(callsTo("POST", "setup/check")).toHaveLength(1);
    expect(document.querySelector('[aria-busy="true"]')).toBeNull();
  });
  expect(screen.queryByText(/This is the last result/)).toBeNull();
});
