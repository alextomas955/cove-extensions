// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { openByHand, form } from "./testWebhookForm";

afterEach(cleanup);

test("a failed connection check makes Try this address unavailable, says why beside it, and leaves the URL to copy", async () => {
  const reason = "Unavailable until the Whisparr connection check passes.";
  render(form({}, reason));
  await openByHand();

  expect(
    screen
      .getByRole<HTMLButtonElement>("button", {
        name: /^Try this address.*Unavailable until the Whisparr connection check passes\.$/,
      })
      .getAttribute("aria-disabled"),
  ).toBe("true");
  expect(screen.getAllByText(reason)).toHaveLength(1);
  expect(screen.getByRole<HTMLButtonElement>("button", { name: "Copy URL" }).disabled).toBe(false);
});
