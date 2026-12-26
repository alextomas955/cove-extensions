// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { neverAnswers } from "../common/lib/testHost";
import { monitoringView } from "../common/lib/testAnswers";
import { WHISPARR_MONITORED } from "./monitoringCopy";
import {
  answers,
  answerEntityRoutes,
  studio,
  control,
  glyphs,
  hasClass,
  answered,
  isUnavailable,
} from "./testMonitorControl";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(answerEntityRoutes);

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.restoreAllMocks();
});

test("the first frame shows a spinner and says what it waits for, and cannot be pressed", async () => {
  const user = userEvent.setup();
  answers.read = neverAnswers;

  render(studio(1));

  expect(glyphs()).toBe(1);
  expect(hasClass(control(), "border-accent")).toBe(false);
  expect(control().getAttribute("aria-label")).toBe("Whisparr. Cove is waiting for Whisparr.");
  expect(isUnavailable(control())).toBe(true);

  await user.click(control());
  expect(screen.queryByRole("menu")).toBeNull();
});

test("a read answering not-monitored paints the mark and no tick", async () => {
  answers.read = () => monitoringView({ present: false });
  render(studio(1));
  await answered();

  expect(glyphs()).toBe(1);
  expect(hasClass(control(), "border-accent")).toBe(false);
  expect(control().getAttribute("aria-label")).toBe("Whisparr: Not added");
});

// After an add without monitoring, the name says the add took.
test("an entity Whisparr has and does not monitor is named apart from one it does not have", async () => {
  render(studio(1));
  await answered();

  expect(control().getAttribute("aria-label")).toBe("Whisparr: Unmonitored");
});

test("the monitored state is a border and a tick, and no accent fill on the control itself", async () => {
  answers.read = () => monitoringView({ monitored: true });

  render(studio(1));
  const button = await screen.findByRole("button", { name: WHISPARR_MONITORED });

  // The state lives on the border plus the tick, never on the mark.
  expect(glyphs()).toBe(2);
  expect(hasClass(button, "border-accent")).toBe(true);

  // The tint that lifts the border is a layer behind the mark.
  expect(hasClass(button, "bg-accent")).toBe(false);
  expect(hasClass(button, "bg-accent/10")).toBe(false);
  const tint = button.querySelector("span.bg-accent\\/10");
  expect(tint, "the accent tint is not drawn behind the mark").not.toBeNull();
  expect(tint?.parentElement).toBe(button);
});

test.each([
  ["futureScenes", "Whisparr: Monitored, new releases"],
  ["allScenes", "Whisparr: Monitored, all scenes"],
] as const)("a studio monitored at %s is named with its scope", async (scope, name) => {
  answers.read = () => monitoringView({ monitored: true, scope });

  render(studio(1));

  expect(await screen.findByRole("button", { name })).toBeTruthy();
});
