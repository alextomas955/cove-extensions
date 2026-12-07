// The expectations are transcribed from the sentences, not computed from the table: a check
// derived from the module it checks agrees with itself however the sentences are wired.
import { expect, test } from "vitest";

import {
  NO_WHISPARR_CONNECTED,
  THE_STATUS_READ_DID_NOT_COMPLETE,
  WHISPARR_STATUS_COULD_NOT_BE_READ,
} from "../common/ui/copy";
import { LIBRARY_REFUSAL_SENTENCES, type LibraryPageRefusal } from "./libraryRefusalLogic";

const LIBRARY_PAGE_REFUSALS: readonly LibraryPageRefusal[] = [
  "none",
  "noInstanceConnected",
  "instanceUnreachable",
  "statusCouldNotBeRead",
];

// The reason for which nothing left Cove, so no claim about Whisparr can be made either way.
const NOTHING_WAS_ASKED = ["noInstanceConnected"] as const;

test("an answered page states nothing", () => {
  expect(LIBRARY_REFUSAL_SENTENCES.none).toBeNull();
});

test("each reason states its own sentence", () => {
  expect(LIBRARY_REFUSAL_SENTENCES.noInstanceConnected).toBe(NO_WHISPARR_CONNECTED);
  expect(LIBRARY_REFUSAL_SENTENCES.instanceUnreachable).toBe(WHISPARR_STATUS_COULD_NOT_BE_READ);
  expect(LIBRARY_REFUSAL_SENTENCES.statusCouldNotBeRead).toBe(THE_STATUS_READ_DID_NOT_COMPLETE);
});

test("no two reasons share a sentence", () => {
  const stated = LIBRARY_PAGE_REFUSALS.map((refusal) => LIBRARY_REFUSAL_SENTENCES[refusal]).filter(
    (sentence) => sentence !== null,
  );

  expect(stated).toHaveLength(LIBRARY_PAGE_REFUSALS.length - 1);
  expect(new Set(stated).size, "two reasons collapsed onto one sentence").toBe(stated.length);
});

test("a reason for which nothing was asked claims nothing about reaching Whisparr", () => {
  for (const refusal of NOTHING_WAS_ASKED) {
    const stated = LIBRARY_REFUSAL_SENTENCES[refusal] ?? "";

    expect(stated, refusal).not.toBe("");
    expect(stated.toLowerCase(), `${refusal} claims Whisparr could not be reached`).not.toContain(
      "could not reach",
    );
  }
});
