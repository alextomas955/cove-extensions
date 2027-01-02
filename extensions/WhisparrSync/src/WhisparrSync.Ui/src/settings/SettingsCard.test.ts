// @vitest-environment jsdom
import { createElement } from "react";
import { expect, test, vi } from "vitest";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { STORED_SETTINGS } from "../common/lib/testAnswers";
import { SettingsCard, type SettingsCardProps } from "./SettingsCard";
import { draftFor, type SettingsDraft } from "./settingsDraft";
import type { UseQualityProfile } from "./useQualityProfile";

const PROFILE: UseQualityProfile = {
  field: {
    value: "",
    options: [
      { value: "", label: "Any (default)" },
      { value: "4", label: "HD-1080p" },
    ],
    disabled: false,
    problem: null,
    note: null,
  },
  choose: () => undefined,
};

function card({
  draft,
  edit = () => undefined,
  qualityProfile = PROFILE,
  source = "stashDb",
}: {
  draft?: Partial<SettingsDraft>;
  edit?: SettingsCardProps["form"]["edit"];
  qualityProfile?: UseQualityProfile;
  source?: SettingsCardProps["source"];
} = {}) {
  return createElement(SettingsCard, {
    qualityProfile,
    whisparrBase: "http://whisparr:6969",
    source,
    form: { draft: { ...draftFor(STORED_SETTINGS), ...draft }, edit },
  });
}

test("the quality profile is chosen from its list", async () => {
  const chosen = vi.fn();
  render(card({ qualityProfile: { ...PROFILE, choose: chosen } }));
  const profile = screen.getByRole("combobox", {
    name: "Quality profile",
    description:
      "Cove adds studios, performers and scenes with this profile. Those already in Whisparr do not change.",
  });

  await userEvent.selectOptions(profile, "HD-1080p");
  expect(chosen).toHaveBeenCalledExactlyOnceWith("4");
});

test("what is wrong with the profile describes its list, and a link opens the page that changes it", () => {
  render(
    card({
      qualityProfile: {
        ...PROFILE,
        field: {
          ...PROFILE.field,
          problem: "Choose another profile.",
          note: "Add one in Whisparr's Settings → Profiles.",
        },
      },
    }),
  );

  expect(
    screen.getByRole("combobox", {
      name: "Quality profile",
      description: /Choose another profile[.]/,
    }),
  ).toBeDefined();
  expect(
    screen.getByRole<HTMLAnchorElement>("link", { name: /Whisparr's Settings → Profiles/ }).href,
  ).toBe("http://whisparr:6969/settings/profiles");
});

test("each replacement choice says what becomes of other files, and choosing one reports it", async () => {
  const chosen = vi.fn();
  render(card({ edit: chosen }));

  expect(
    screen.getByRole("radiogroup", {
      name: "When Whisparr replaces a file",
      description:
        'Whisparr deletes the old file, also if you added it yourself. You cannot get it back, unless "Recycling Bin" is set in Whisparr.',
    }),
  ).toBeDefined();
  const keepOthers = screen.getByRole<HTMLInputElement>("radio", {
    name: "Keep other files of the scene",
    description: "They stay on the scene beside the new file.",
  });
  const keepNew = screen.getByRole<HTMLInputElement>("radio", {
    name: "Keep only the new file",
    description: "Cove takes other files off the scene. They stay on disk.",
  });
  expect([keepOthers.checked, keepNew.checked]).toEqual([true, false]);

  await userEvent.click(keepNew);
  expect(chosen).toHaveBeenCalledExactlyOnceWith({ upgradeBehavior: "replace" });
});

test("each choice for a deleted file says what Whisparr then does, and choosing one reports it", async () => {
  const chosen = vi.fn();
  render(card({ edit: chosen }));

  const group = screen.getByRole("radiogroup", {
    name: "When you delete a file in Cove",
    description: "Only when Cove has no other video of the scene.",
  });
  const radio = (name: string, description: string) =>
    within(group).getByRole<HTMLInputElement>("radio", { name, description });
  const unmonitor = radio(
    "Unmonitor the scene",
    'Whisparr does not download it again. "Monitor all scenes" on a studio or performer can monitor it again.',
  );
  const exclude = radio(
    "Exclude it",
    "Whisparr does not add or download it until you remove the exclusion.",
  );
  const keep = radio("Leave it monitored", "Whisparr can download it again.");
  expect([unmonitor.checked, exclude.checked, keep.checked]).toEqual([true, false, false]);

  await userEvent.click(exclude);
  await userEvent.click(keep);
  expect(chosen.mock.calls).toEqual([
    [{ deletedFileBehavior: "exclude" }],
    [{ deletedFileBehavior: "keepMonitored" }],
  ]);
});

test("each choice for a new video says what Whisparr then shows, and choosing one reports it", async () => {
  const chosen = vi.fn();
  render(card({ edit: chosen }));

  const group = screen.getByRole("radiogroup", {
    name: "When a new video gets its ID",
    description:
      "Whisparr finds scenes only by StashDB ID. Nothing is downloaded. Files added before you save this are left out. For those, use Library sync.",
  });
  const radio = (name: string, description: string) =>
    within(group).getByRole<HTMLInputElement>("radio", { name, description });
  const nothing = radio("Do nothing", "Whisparr does not know that you have the file.");
  const link = radio(
    "Tell Whisparr, but do not add the scene",
    "If Whisparr does not have the scene, the video is skipped. Choose this if Whisparr should have only what you add yourself.",
  );
  const add = radio(
    "Tell Whisparr, and add the scene",
    "If Whisparr does not have the scene, Cove adds it unmonitored, unless you excluded it. Choose this if Whisparr should have all your new videos.",
  );
  expect([nothing.checked, link.checked, add.checked]).toEqual([true, false, false]);

  await userEvent.click(link);
  await userEvent.click(add);
  expect(chosen.mock.calls).toEqual([
    [{ newVideoBehavior: "link" }],
    [{ newVideoBehavior: "addAndLink" }],
  ]);
});

test.each([
  [
    "thePornDb" as const,
    "Whisparr finds scenes only by ThePornDB ID. Nothing is downloaded. Files added before you save this are left out. For those, use Library sync.",
  ],
  [
    null,
    "Nothing is downloaded. Files added before you save this are left out. For those, use Library sync.",
  ],
])("the help for a new video names the source %s", (source, description) => {
  render(card({ source }));

  expect(
    screen.getByRole("radiogroup", { name: "When a new video gets its ID", description }),
  ).toBeDefined();
});

test("the performer choices share one help text, and choosing one reports it", async () => {
  const chosen = vi.fn();
  render(card({ edit: chosen }));

  expect(
    screen.getByRole("radiogroup", {
      name: "Performers shown in Whisparr",
      description:
        "Showing a performer downloads nothing. If you hide one that Cove showed, it stays hidden.",
    }),
  ).toBeDefined();
  const radio = (name: string, description: string) =>
    screen.getByRole<HTMLInputElement>("radio", { name, description });
  expect(
    radio(
      "Performers in scenes you have",
      "Shown once Cove links the scene or Whisparr imports it.",
    ).checked,
  ).toBe(true);
  expect(
    radio("Only performers you add yourself", "Performers already shown stay shown.").checked,
  ).toBe(false);

  await userEvent.click(
    radio(
      "Every performer in the scenes of linked studios and performers",
      "Also in scenes you do not have.",
    ),
  );
  expect(chosen).toHaveBeenCalledExactlyOnceWith({ performersInWhisparr: "inEveryScene" });
});
