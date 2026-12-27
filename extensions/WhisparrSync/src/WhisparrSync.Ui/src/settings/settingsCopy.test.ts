import { expect, it } from "vitest";

import { connectionFailure } from "./settingsCopy";

it("says what a local address means where Whisparr did not answer at it", () => {
  expect(connectionFailure("unreachable", "http://localhost:6969")).toBe(
    "Cove could not reach Whisparr at http://localhost:6969. That address is the computer or container Cove runs in. If Whisparr runs in another one, enter its container name or IP address.",
  );
});
