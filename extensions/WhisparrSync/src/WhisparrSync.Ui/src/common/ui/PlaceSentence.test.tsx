// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { CoveLinksContext, PlaceSentence } from "./PlaceSentence";

const navigateToUrl = vi.hoisted(() => vi.fn((_url: string) => true));
vi.mock("@cove/runtime/components", () => ({ navigateToUrl }));

beforeEach(() => {
  navigateToUrl.mockClear();
});
afterEach(cleanup);

const TWO_COVE_PLACES =
  "Add a metadata server in Settings → Data Sources & Data → Metadata Servers. The reason is in Settings → System Info → Logs.";

const WHISPARR_PLACE =
  "Whisparr refused the API key. Copy the API key from Whisparr's Settings → General.";

function draw(sentence: string, coveLinks = true) {
  return render(
    <CoveLinksContext value={coveLinks}>
      <PlaceSentence sentence={sentence} />
    </CoveLinksContext>,
  );
}

test("every Cove place in the sentence links to its route in this tab", async () => {
  const user = userEvent.setup();
  const { container } = draw(TWO_COVE_PLACES);

  const servers = screen.getByRole("link", {
    name: "Settings → Data Sources & Data → Metadata Servers",
  });
  const logs = screen.getByRole("link", { name: "Settings → System Info → Logs" });
  expect(servers.getAttribute("href")).toBe("/settings/data-sources/metadata-servers");
  expect(logs.getAttribute("href")).toBe("/settings/system-info/logs");
  expect(container.textContent).toBe(TWO_COVE_PLACES);

  await user.click(logs);

  expect(navigateToUrl.mock.calls).toEqual([["/settings/system-info/logs"]]);
});

test("a Cove place is plain text for an account that cannot open settings", () => {
  const { container } = draw(TWO_COVE_PLACES, false);

  expect(screen.queryByRole("link")).toBeNull();
  expect(container.textContent).toBe(TWO_COVE_PLACES);
});

test("a modified press on a Cove place leaves it to the browser", async () => {
  const user = userEvent.setup();
  draw(TWO_COVE_PLACES);

  await user.keyboard("{Control>}");
  await user.click(screen.getByRole("link", { name: "Settings → System Info → Logs" }));
  await user.keyboard("{/Control}");

  expect(navigateToUrl).not.toHaveBeenCalled();
});

test("a Whisparr place is plain text where Whisparr's web address is not known", () => {
  const { container } = draw(WHISPARR_PLACE);

  expect(screen.queryByRole("link")).toBeNull();
  expect(container.textContent).toBe(WHISPARR_PLACE);
});

test("a Whisparr place opens that page of Whisparr in a new tab and says so", () => {
  render(
    <>
      {/* From the host's stylesheet. A name puts a space before an element out of the text's flow. */}
      <style>{".sr-only { position: absolute }"}</style>
      <PlaceSentence sentence={WHISPARR_PLACE} whisparrBase="http://whisparr:6969/" />
    </>,
  );

  const link = screen.getByRole("link", {
    name: "Whisparr's Settings → General (opens in a new tab)",
  });
  expect(link.getAttribute("href")).toBe("http://whisparr:6969/settings/general");
  expect(link.getAttribute("target")).toBe("_blank");
});
