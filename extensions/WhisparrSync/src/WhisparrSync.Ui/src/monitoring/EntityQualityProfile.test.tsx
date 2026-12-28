// @vitest-environment jsdom
import { beforeEach, expect, test } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, neverAnswers, onRoute } from "../common/lib/testHost";
import { monitoringView, qualityProfiles, refusal } from "../common/lib/testAnswers";
import { choicePanel } from "../common/ui/testChoicePanel";
import {
  answerEntityRoutes,
  answers,
  control,
  isUnavailable,
  notices,
  openMenu,
  posted,
  reads,
  studio,
} from "./testMonitorControl";

const PROFILES = qualityProfiles({
  qualityProfiles: [
    { id: 4, name: "Any", cutoffName: null },
    { id: 2, name: "HD-1080p", cutoffName: "WEBDL-1080p" },
    { id: 5, name: "Ultra-HD", cutoffName: "WEBDL-2160p" },
  ],
});

const row = () => screen.getByRole("menuitem", { name: "Quality profile" });

beforeEach(() => {
  answerEntityRoutes();
  answers.read = () => monitoringView({ qualityProfileId: 2 });
  answers.profiles = () => PROFILES;
  onRoute("POST", "entity/studio/1/quality-profile", () => {
    answers.read = () => monitoringView({ qualityProfileId: 5 });
    return { refusal: refusal("none") };
  });
});

async function openProfiles(user: ReturnType<typeof userEvent.setup>): Promise<void> {
  render(studio(1));
  await openMenu(user);
  await user.click(row());
}

test("the menu names the profile Whisparr has, and the choice of another is sent and stated", async () => {
  const user = userEvent.setup();
  render(studio(1));
  await openMenu(user);
  expect(
    await within(row()).findByText("HD-1080p, for scenes Whisparr adds from now on."),
  ).toBeTruthy();

  await user.click(row());

  const choices = screen.getAllByRole("menuitemradio");
  expect(choices.map((one) => [one.textContent, one.getAttribute("aria-checked")])).toEqual([
    ["AnyNo upgrades", "false"],
    ["HD-1080pUpgrades until WEBDL-1080p", "true"],
    ["Ultra-HDUpgrades until WEBDL-2160p", "false"],
  ]);
  expect(choicePanel().textContent).toContain(
    "Used for scenes Whisparr adds from now on. Scenes already in Whisparr keep their profile.",
  );

  await user.click(choices[2]);

  expect(callsTo("POST", "entity/studio/1/quality-profile").map((sent) => sent.body)).toEqual([
    { qualityProfileId: 5 },
  ]);
  expect(screen.queryByRole("menu")).toBeNull();
  await waitFor(() =>
    expect(notices()).toEqual([
      "Quality profile: Ultra-HD. Used for scenes Whisparr adds from now on.",
    ]),
  );
  await waitFor(() => expect(reads()).toBe(2));
  await user.click(control());
  expect(
    await within(row()).findByText("Ultra-HD, for scenes Whisparr adds from now on."),
  ).toBeTruthy();
});

test("the choice of the profile Whisparr has closes the panel and sends nothing", async () => {
  const user = userEvent.setup();
  await openProfiles(user);

  await user.click(await screen.findByRole("menuitemradio", { name: "HD-1080p" }));

  expect(screen.queryByRole("menu")).toBeNull();
  expect(posted()).toEqual([]);
});

test("profiles that were not read say so, and Try again reads them", async () => {
  const user = userEvent.setup();
  answers.profiles = () => qualityProfiles({ qualityProfiles: null });
  await openProfiles(user);

  expect(
    await screen.findByRole("region", {
      name: "Cove could not read the quality profiles from Whisparr",
    }),
  ).toBeTruthy();
  answers.profiles = () => PROFILES;
  await user.click(screen.getByRole("button", { name: "Try again" }));

  expect(await screen.findAllByRole("menuitemradio")).toHaveLength(3);
});

test("the profiles are waited for, and until then the menu names none", async () => {
  const user = userEvent.setup();
  answers.profiles = neverAnswers;
  render(studio(1));
  await openMenu(user);
  expect(within(row()).getByText("For scenes Whisparr adds from now on.")).toBeTruthy();

  await user.click(row());

  expect(within(choicePanel()).getByRole("status").textContent).toBe(
    "Cove is waiting for Whisparr.",
  );
});

test("a studio Whisparr does not have is offered no quality profile, and none are read", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ present: false });
  render(studio(1));
  await openMenu(user);

  expect(screen.getAllByRole("menuitem").some(isUnavailable)).toBe(false);
  expect(screen.queryByRole("menuitem", { name: "Quality profile" })).toBeNull();
  expect(callsTo("GET", "adding/quality-profiles")).toEqual([]);
});
