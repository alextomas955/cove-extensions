// @vitest-environment jsdom
import { beforeEach, expect, test } from "vitest";
import { render, screen } from "@testing-library/react";

import { onRoute } from "../../common/lib/testHost";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { HEALTHY, SETUP_READY, WHISPARR_VERSION } from "../../common/lib/testAnswers";
import { REGISTERED, Status } from "../setup/testSetupStatusCard";

beforeEach(() => {
  onRoute("GET", "whisparr-health", HEALTHY);
});

test.each([
  {
    named: "an import that arrived",
    registration: { view: REGISTERED, readFailed: false },
    sentence: "Last import: 2 min ago.",
    muted: true,
  },
  {
    named: "no import yet",
    registration: { view: { ...REGISTERED, lastImportAtUtc: null }, readFailed: false },
    sentence: "No import yet.",
    muted: true,
  },
  {
    named: "a webhook never checked",
    registration: { view: { ...REGISTERED, status: "notCheckedYet" as const }, readFailed: false },
    sentence: "Cove has not checked the import webhook yet.",
    muted: true,
  },
  {
    named: "a webhook Whisparr does not have",
    registration: { view: { ...REGISTERED, status: "notRegistered" as const }, readFailed: false },
    sentence: "Whisparr does not have Cove's import webhook.",
    muted: false,
  },
  {
    named: "a status that could not be read",
    registration: { view: null, readFailed: true },
    sentence: "Cove could not read the webhook status. Select Check again.",
    muted: false,
  },
])(
  "a ready setup states the import webhook's status: $named",
  async ({ registration, sentence, muted }) => {
    onRoute("GET", "setup", SETUP_READY);
    render(withQueryClient(<Status registration={registration} />));

    await screen.findByRole("heading", { name: `Connected to Whisparr ${WHISPARR_VERSION}` });
    expect(screen.getByText(sentence).classList.contains("text-secondary")).toBe(muted);
  },
);

test("a delivery that carried the secret in the address adds the standing note under the status", async () => {
  onRoute("GET", "setup", SETUP_READY);
  render(
    withQueryClient(
      <Status
        registration={{
          view: { ...REGISTERED, lastEventSecretPosition: "address" },
          readFailed: false,
        }}
      />,
    ),
  );

  expect((await screen.findByRole("note")).textContent).toBe(
    "The webhook secret is in the URL, where proxies can log it. To move it to a header, select Try this address in Connection → Import webhook.",
  );
});
