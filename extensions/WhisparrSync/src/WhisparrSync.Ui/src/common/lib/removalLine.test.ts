import { expect, test } from "vitest";

import type { DownloadRemovalResult, SceneDownload, WhisparrEntityState } from "../../wire";
import { CHANGE_DID_NOT_FINISH, INSTANCE_HOLDS_NO_SUCH_ENTRY, INSTANCE_REFUSED } from "../ui/copy";
import { removalLine, type RemovalPress } from "./removalLine";
import { refusal, removalResult, sceneDownload } from "./testAnswers";

const RUNS = sceneDownload();
const FINISHED = sceneDownload({ stage: "importBlocked", percent: null, canBeRemoved: false });

const after = (state: WhisparrEntityState, ...downloads: SceneDownload[]) => ({ state, downloads });

const answered = (
  outcome: DownloadRemovalResult["outcome"],
  why: DownloadRemovalResult["refusal"]["kind"] = "none",
): RemovalPress<void> => ({
  kind: "answered",
  sent: undefined,
  answer: removalResult({ outcome, refusal: refusal(why) }),
});

const LOST: RemovalPress<void> = { kind: "unanswered", sent: undefined, notTaken: false };

test.each<[string, RemovalPress<void>, ReturnType<typeof after> | null, string, string]>([
  [
    "a removal",
    answered("removed"),
    after("unmonitored", FINISHED),
    "done",
    "Download removed. The scene is not monitored.",
  ],
  [
    "a removal, before the scene is read again",
    answered("removed"),
    null,
    "done",
    "Download removed. The scene is not monitored.",
  ],
  [
    "a download that was gone",
    answered("noDownloadFound"),
    after("excluded"),
    "info",
    "No running download any more. The scene is not monitored.",
  ],
  [
    "a download that Whisparr kept",
    answered("notRemoved", "instanceRefused"),
    after("unmonitored", RUNS),
    "problem",
    "The scene is not monitored. The download goes on, because Whisparr could not remove it. Try again.",
  ],
  [
    "a download that Whisparr kept, and that ended since",
    answered("notRemoved", "instanceRefused"),
    after("unmonitored", FINISHED),
    "problem",
    "The scene is not monitored. Cove could not confirm that the download was removed. To check, open Whisparr's Activity → Queue.",
  ],
  [
    "a removal that Whisparr did not answer",
    answered("notRemoved", "didNotReachWhisparr"),
    after("unmonitored"),
    "problem",
    "The scene is not monitored. Cove could not confirm that the download was removed. To check, open Whisparr's Activity → Queue.",
  ],
  [
    "a Whisparr that was not reached",
    answered("nothingChanged", "didNotReachWhisparr"),
    after("monitored", RUNS),
    "problem",
    CHANGE_DID_NOT_FINISH,
  ],
  [
    "a scene that left Whisparr",
    answered("nothingChanged", "whisparrHasNoEntryForScene"),
    after("notAdded"),
    "problem",
    INSTANCE_HOLDS_NO_SUCH_ENTRY,
  ],
  [
    "a refusal by Whisparr",
    answered("nothingChanged", "instanceRefused"),
    after("monitored", RUNS),
    "problem",
    INSTANCE_REFUSED,
  ],
  ["no answer", LOST, after("monitored", RUNS), "problem", CHANGE_DID_NOT_FINISH],
  [
    "an account without the right to delete files",
    { kind: "refused", sent: undefined, by: "filesDeletePermission" },
    after("monitored", RUNS),
    "problem",
    "Nothing was changed. Your Cove account cannot remove downloads. It needs the Files delete permission.",
  ],
])("%s is stated", (_, press, scene, mark, sentence) =>
  expect(removalLine(press, scene)).toEqual({ mark, sentence }),
);

test.each<[string, RemovalPress<void>, ReturnType<typeof after>]>([
  ["a removal of a scene that is monitored again", answered("removed"), after("monitored")],
  ["a lost answer, once the scene shows the removal", LOST, after("unmonitored", FINISHED)],
])("%s has nothing to say", (_, press, scene) => expect(removalLine(press, scene)).toBeNull());
