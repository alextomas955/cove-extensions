// @vitest-environment jsdom
import { createElement } from "react";
import { afterEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { STORED_SETTINGS } from "../common/lib/testAnswers";
import { SettingsCard, type SettingsCardProps } from "./SettingsCard";
import { draftFor, type SettingsDraft } from "./settingsDraftLogic";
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
}: {
  draft?: Partial<SettingsDraft>;
  edit?: SettingsCardProps["form"]["edit"];
  qualityProfile?: UseQualityProfile;
} = {}) {
  return createElement(SettingsCard, {
    qualityProfile,
    whisparrBase: "http://whisparr:6969",
    form: { draft: { ...draftFor(STORED_SETTINGS), ...draft }, edit },
  });
}

afterEach(cleanup);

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

test("each replacement choice says what the scene plays, and choosing one reports it", async () => {
  const chosen = vi.fn();
  render(card({ edit: chosen }));

  expect(screen.getByRole("radiogroup", { name: "When Whisparr replaces a file" })).toBeDefined();
  const keepBoth = screen.getByRole<HTMLInputElement>("radio", {
    name: "Keep both files",
    description:
      "The scene plays the old file. If Whisparr deletes it, the scene plays the new one.",
  });
  const keepNew = screen.getByRole<HTMLInputElement>("radio", {
    name: "Keep only the new file",
    description:
      "The scene plays the new file. An old file that Cove linked stays in your library folder.",
  });
  expect([keepBoth.checked, keepNew.checked]).toEqual([true, false]);

  await userEvent.click(keepNew);
  expect(chosen).toHaveBeenCalledExactlyOnceWith({ upgradeBehavior: "replace" });
});

test("the scan choice is a switch with its own name and help, and flipping it reports the new state", async () => {
  const chosen = vi.fn();
  render(card({ draft: { linkAfterScan: true }, edit: chosen }));

  const choice = screen.getByRole("switch", {
    name: "Link new files after each Cove scan",
    description:
      "Whisparr then shows that you have the scene. Scenes that Whisparr does not have are left out.",
  });
  expect(choice.getAttribute("aria-checked")).toBe("true");

  await userEvent.click(choice);
  expect(chosen).toHaveBeenCalledExactlyOnceWith({ linkAfterScan: false });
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
