import { expect, test } from "vitest";

import { runningIn } from "./downloads";
import { sceneDownload } from "./testAnswers";

const blocked = sceneDownload({ stage: "importBlocked", percent: null, canBeRemoved: false });
const runs = sceneDownload();

test("an account that may not remove a download still sees which ones run", () => {
  const notOffered = sceneDownload({ canBeRemoved: false });
  expect(runningIn([blocked, notOffered])).toEqual([notOffered]);
  expect(runningIn([blocked, runs])).toEqual([runs]);
  expect(runningIn([blocked])).toEqual([]);
});
