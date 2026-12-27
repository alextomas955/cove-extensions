/** What the last save of a folder's path came to, and where the keyboard focus goes with it. */
import type { FolderAgreementRootLine } from "../../wire";
import { OutcomeLine } from "../../common/ui/OutcomeLine";
import {
  folderSaveOutcome,
  needOf,
  pathRemoved,
  saveSettled,
  type FolderPress,
} from "./folderAgreementLogic";
import type { UseFolderAgreement } from "./useFolderAgreement";
import { useKeptFocus } from "../useKeptFocus";

export function SaveAnswer({
  folders,
  line,
  ...props
}: Readonly<{
  id: string;
  folders: UseFolderAgreement;
  line: FolderAgreementRootLine;
  checkAgainOffered: boolean;
}>) {
  const answer = folders.answers[line.root];
  // Remove this path goes away with the set path, and Save once the folder needs nothing and its
  // field is closed.
  const gone = pathRemoved(answer)
    ? line.mapping === null
    : needOf(line) === null && !folders.isOpen(line.root);
  return <AnswerLine {...props} answer={answer} gone={gone} />;
}

/** The answer to a removal that took the folder's own row away with its path. */
export function RemovedRowAnswer({
  folders,
  lines,
}: Readonly<{ folders: UseFolderAgreement; lines: readonly FolderAgreementRootLine[] }>) {
  const root = Object.keys(folders.answers).findLast(
    (answered) =>
      pathRemoved(folders.answers[answered]) && !lines.some((line) => line.root === answered),
  );
  // Keyed by the folder, so a second removal takes the focus as the first did.
  return root === undefined ? null : (
    <AnswerLine key={root} answer={folders.answers[root]} gone checkAgainOffered={false} />
  );
}

function AnswerLine({
  id,
  answer,
  gone,
  checkAgainOffered,
}: Readonly<{
  id?: string;
  answer: FolderPress | undefined;
  /** Whether the control that was pressed goes away once the save has settled the folder. */
  gone: boolean;
  checkAgainOffered: boolean;
}>) {
  const settled = saveSettled(answer);
  const place = useKeptFocus(settled && gone, settled);
  const said = answer === undefined ? null : folderSaveOutcome(answer, checkAgainOffered);
  return (
    <div id={id} ref={place} tabIndex={-1} className="outline-none">
      <OutcomeLine
        kind={said?.kind ?? "muted"}
        sentence={said?.sentence ?? null}
        className={said === null ? undefined : "pt-2"}
        coveLinks
      />
    </div>
  );
}
