// @vitest-environment jsdom
import { createElement } from "react";
import { afterEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import type { CallbackView } from "../wire";
import { ImportsSection, type ImportsSectionProps } from "./ImportsSection";

const REGISTERED: CallbackView = {
  status: "registered",
  secretHeader: "X-Cove-Whisparr-Sync-Secret",
  secret: "6d1f3a9c88b24e07",
  registeredAddress: "http://cove:5073/api/extensions/whisparrsync/callback",
  lastEventSecretPosition: "outOfBand",
  lastImportAtUtc: "2026-12-12T09:20:00Z",
  refusal: null,
  registrationIsSafe: true,
};

function section(overrides: Partial<ImportsSectionProps> = {}) {
  return createElement(ImportsSection, {
    view: REGISTERED,
    readFailed: false,
    now: Date.parse("2026-12-12T09:30:00Z"),
    webhookForm: null,
    behavior: "add",
    onBehaviorChange: () => undefined,
    ...overrides,
  });
}

afterEach(cleanup);

test.each<[string, Partial<ImportsSectionProps>, string]>([
  ["reading", { view: null }, "Reading the callback status…"],
  ["registered", {}, "Registered. Last import: 10 min ago."],
  [
    "never checked",
    { view: { ...REGISTERED, status: "notCheckedYet" } },
    "Cove has not checked this instance for its callback yet.",
  ],
  ["unreadable", { view: null, readFailed: true }, "Cove could not read the callback status."],
])("a %s webhook says so", (_named, props, sentence) => {
  render(section(props));

  expect(screen.getByText(sentence)).toBeDefined();
});

test("each choice states what it does to the file Cove holds, and choosing one reports it", async () => {
  const chosen = vi.fn();
  render(section({ onBehaviorChange: chosen }));

  const keepBoth = screen.getByRole<HTMLInputElement>("radio", {
    name: "Keep both files",
    description:
      "Both files stay, until Cove's next scan notices the old one is gone. Nothing is removed from disk.",
  });
  const keepNew = screen.getByRole<HTMLInputElement>("radio", {
    name: "Keep only the new file",
    description:
      "The new file replaces the old one in the scene. The old file stays on disk for Whisparr to remove.",
  });
  expect([keepBoth.checked, keepNew.checked]).toEqual([true, false]);

  await userEvent.click(keepNew);
  expect(chosen).toHaveBeenCalledExactlyOnceWith("replace");
});
