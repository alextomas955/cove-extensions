import { ApiError } from "@cove-extensions/ui-shared/extensionRequest";
import { expect, test } from "vitest";

import { pressOf } from "./press";
import { ProblemError } from "./wireErrors";

const sent = { body: { action: "leaveOff" } };

test("a control that was not pressed is at rest", () =>
  expect(pressOf({ status: "idle" })).toEqual({ kind: "atRest" }));

test("a press says what it sent, while it is on its way and once it is answered", () => {
  expect(pressOf({ status: "pending", variables: sent })).toEqual({ kind: "inFlight", sent });
  expect(pressOf({ status: "success", variables: sent, data: "done" })).toEqual({
    kind: "answered",
    sent,
    answer: "done",
  });
});

test.each([
  [
    "a setup check that fails",
    new ProblemError(409, "", "/setup/renaming", "SETUP_INCOMPLETE"),
    { kind: "refused", sent, by: "setup" },
  ],
  [
    "a Whisparr that does not answer the setup check",
    new ProblemError(409, "", "/setup/renaming", "WHISPARR_UNREACHABLE"),
    { kind: "refused", sent, by: "unreachable" },
  ],
  [
    "a permission the account lacks",
    new ApiError(403, "", "/scene/1/add"),
    { kind: "refused", sent, by: "usePermission" },
  ],
  [
    "a permission for the settings page the account lacks",
    new ApiError(403, '{"missing":["extensions.configure"]}', "/setup/renaming"),
    { kind: "refused", sent, by: "configurePermission" },
  ],
  [
    "the right to delete files, which the account lacks",
    new ApiError(403, '{"missing":["files.delete"]}', "/scene/1/remove-download"),
    { kind: "refused", sent, by: "filesDeletePermission" },
  ],
  [
    "a problem of another kind",
    new ProblemError(400, "", "/setup/renaming", "INVALID_REQUEST"),
    { kind: "unanswered", sent, notTaken: true },
  ],
  [
    "a server that broke down",
    new ApiError(500, "", "/setup/renaming"),
    { kind: "unanswered", sent, notTaken: false },
  ],
  [
    "a request that never arrived",
    new TypeError("Failed to fetch"),
    { kind: "unanswered", sent, notTaken: false },
  ],
])("a press that failed on %s says so", (_name, error, press) =>
  expect(pressOf({ status: "error", variables: sent, error })).toEqual(press),
);
