// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render } from "@testing-library/react";

import { CONNECT_TESTING } from "./settingsCopy";
import { CONNECTED, WHISPARR_VERSION } from "../common/lib/testAnswers";
import { SENT, section } from "./testConnectionControls";

afterEach(cleanup);

test("a connected test names the version Whisparr reported, and nothing else", () => {
  const { container: host } = render(
    section({
      testPress: {
        kind: "answered",
        sent: SENT,
        answer: { ...CONNECTED, branch: "develop" },
      },
    }),
  );

  const line = [...host.querySelectorAll("span")].find((span) =>
    span.textContent.startsWith("Connected to"),
  );
  expect(line?.textContent).toBe(`Connected to Whisparr ${WHISPARR_VERSION}.`);
});

test("a pressed control reads as busy and cannot be pressed again", () => {
  const { container: host } = render(section({ testPress: { kind: "inFlight", sent: SENT } }));

  const busy = host.querySelector('[aria-busy="true"]');
  expect(
    busy,
    "nothing on the page was announced busy while the test was in flight",
  ).not.toBeNull();

  const pressed = busy?.querySelector("button");
  expect(pressed?.textContent).toContain(CONNECT_TESTING);
  expect(
    pressed?.getAttribute("aria-disabled"),
    "the control could be pressed a second time while in flight",
  ).toBe("true");
});
