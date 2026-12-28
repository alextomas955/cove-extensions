// @vitest-environment jsdom
import { beforeEach, expect, test } from "vitest";
import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, neverAnswers, onRoute } from "../common/lib/testHost";
import { qualityProfiles, refusal, setupFailing } from "../common/lib/testAnswers";
import { createSetupQueryClient } from "../common/lib/testSetup";
import { choicePanel } from "../common/ui/testChoicePanel";
import type { RefusalKind } from "../wire";
import { control, mount, values, view } from "./testSceneTab";

const CHANGE = "scene/1/quality-profile";

const HD = { qualityProfileId: 2, qualityProfileName: "HD-1080p", cutoffName: "WEBDL-1080p" };

const button = () => control("Quality profile: HD-1080p. Change");

beforeEach(() => {
  onRoute(
    "GET",
    "adding/quality-profiles",
    qualityProfiles({
      qualityProfiles: [
        { id: 2, name: "HD-1080p", cutoffName: "WEBDL-1080p" },
        { id: 5, name: "Ultra-HD", cutoffName: "WEBDL-2160p" },
      ],
    }),
  );
});

test("the choice of another profile is sent, stated, and the facts are read again", async () => {
  const user = userEvent.setup();
  onRoute("POST", CHANGE, () => {
    onRoute(
      "GET",
      "scene/1",
      view({ qualityProfileId: 5, qualityProfileName: "Ultra-HD", cutoffName: "WEBDL-2160p" }),
    );
    return { refusal: refusal("none") };
  });
  await mount(view(HD));

  await user.click(button());
  await user.click(await screen.findByRole("menuitemradio", { name: "Ultra-HD" }));

  expect(callsTo("POST", CHANGE).map((sent) => sent.body)).toEqual([{ qualityProfileId: 5 }]);
  expect(
    await screen.findByText(
      "Quality profile: Ultra-HD. Whisparr uses it for the next release it finds. It does not search now.",
    ),
  ).toBeTruthy();
  await waitFor(() => expect(values()).toEqual(["Ultra-HD", "WEBDL-2160p"]));
  expect(screen.getByText(/^Search can download this scene\./)).toBeTruthy();
});

test.each([
  [null, "Whisparr uses it for the next release it finds. It does not search now."],
  [
    "WEBDL-720p",
    "Whisparr uses it for the next release it finds, also to replace the file it has. It does not search now.",
  ],
])(
  "with a file of quality %s, the panel says what the profile is for",
  async (qualityName, use) => {
    const user = userEvent.setup();
    await mount(view({ ...HD, qualityName }));

    await user.click(button());

    await screen.findByRole("menuitemradio", { name: "HD-1080p", checked: true });
    expect(choicePanel().textContent).toContain(use);
  },
);

test.each<[RefusalKind, string]>([
  [
    "chosenQualityProfileGone",
    "Nothing was changed. Ultra-HD is no longer in Whisparr. Choose another quality profile.",
  ],
  [
    "instanceRefused",
    "Nothing was changed. Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
  ],
  ["didNotReachWhisparr", "Cove could not finish the change. Try again."],
])("a change that ended with %s says so", async (kind, sentence) => {
  const user = userEvent.setup();
  onRoute("POST", CHANGE, { refusal: refusal(kind) });
  await mount(view(HD));

  await user.click(button());
  await user.click(await screen.findByRole("menuitemradio", { name: "Ultra-HD" }));

  expect(await screen.findByText(sentence)).toBeTruthy();
});

test("a change that is on its way holds the button", async () => {
  const user = userEvent.setup();
  onRoute("POST", CHANGE, neverAnswers);
  await mount(view(HD));

  await user.click(button());
  await user.click(await screen.findByRole("menuitemradio", { name: "Ultra-HD" }));

  await user.click(
    await screen.findByRole("button", {
      name: "Quality profile: HD-1080p. Change. Cove is waiting for Whisparr.",
    }),
  );
  expect(screen.queryByRole("menu")).toBeNull();
});

test("the profile is text while the setup is not finished", async () => {
  await mount(
    view(HD),
    createSetupQueryClient(setupFailing({ kind: "callback", reason: "notRegistered" })),
  );

  expect(values()).toEqual(["HD-1080p", "WEBDL-1080p"]);
  expect(screen.queryByRole("button", { name: /^Quality profile/ })).toBeNull();
});
