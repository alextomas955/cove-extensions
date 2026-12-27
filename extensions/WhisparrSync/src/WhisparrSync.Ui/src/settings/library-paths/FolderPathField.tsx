/** The field for the path Whisparr reaches a library folder at, and the control that takes a set path off. */
import { Field, HELPER_CLASS, INPUT_CLASS } from "@cove-extensions/ui-shared";

import type { FolderAgreementRootLine } from "../../wire";
import { DisabledControl } from "../../common/ui/DisabledControl";
import {
  FOLDER_AGREEMENT_AFTER_WITHDRAW,
  FOLDER_AGREEMENT_PATH,
  FOLDER_AGREEMENT_PATH_PLACEHOLDER,
  FOLDER_AGREEMENT_SAVE,
  FOLDER_AGREEMENT_SAVE_IS_RUNNING,
  FOLDER_AGREEMENT_WITHDRAW,
  LIBRARY_PATHS_ONLY_IF_USED,
} from "./libraryPathsCopy";
import { pathInForce, pathSaveRefusal } from "./folderAgreementLogic";
import type { UseFolderAgreement } from "./useFolderAgreement";

/** Takes back the path a reader entered. Drawn as a button, or as `className` says. */
export function Withdraw({
  folders,
  root,
  className,
}: Readonly<{ folders: UseFolderAgreement; root: string; className?: string }>) {
  return (
    <DisabledControl
      name={FOLDER_AGREEMENT_WITHDRAW}
      nameSuffix={root}
      variant={className === undefined ? "ghost" : "plain"}
      className={className}
      reason={folders.press.kind === "inFlight" ? FOLDER_AGREEMENT_SAVE_IS_RUNNING : null}
      onClick={() => {
        folders.withdraw(root);
      }}
    />
  );
}

export function PathField({
  folders,
  line,
  answerId,
}: Readonly<{
  folders: UseFolderAgreement;
  line: FolderAgreementRootLine;
  /** The id of what the last save came to, which describes the field. */
  answerId: string;
}>) {
  const { root, mapping, state } = line;
  const { press } = folders;
  const path = folders.drafts[root] ?? pathInForce(line) ?? "";
  // One save runs at a time, so another folder's save holds this one too.
  const running = press.kind === "inFlight" ? FOLDER_AGREEMENT_SAVE_IS_RUNNING : null;
  return (
    <div>
      {/* The column's head or the line's own word names the field, so it draws no label. */}
      <Field
        label=""
        helper={state === "notFoundInWhisparr" ? LIBRARY_PATHS_ONLY_IF_USED : undefined}
      >
        {(id, describedBy) => (
          <div className="flex flex-wrap items-center gap-3">
            <div className="min-w-0 flex-1">
              <input
                id={id}
                type="text"
                placeholder={FOLDER_AGREEMENT_PATH_PLACEHOLDER}
                aria-label={`${FOLDER_AGREEMENT_PATH}: ${root}`}
                aria-describedby={
                  describedBy === undefined ? answerId : `${describedBy} ${answerId}`
                }
                value={path}
                disabled={running !== null}
                onChange={(e) => {
                  folders.editPath(root, e.target.value);
                }}
                className={`${INPUT_CLASS} font-mono`}
              />
            </div>
            <DisabledControl
              name={FOLDER_AGREEMENT_SAVE}
              nameSuffix={root}
              variant="ghost"
              reason={running ?? pathSaveRefusal(line, path)}
              busy={press.kind === "inFlight" && press.sent.body.coveRoot === root}
              onClick={() => {
                folders.save(root, path);
              }}
            />
          </div>
        )}
      </Field>
      {mapping !== null && path === mapping ? (
        <p className={`mt-1 flex flex-wrap items-center gap-x-2 ${HELPER_CLASS}`}>
          <Withdraw
            folders={folders}
            root={root}
            className="shrink-0 py-1 text-xs text-accent hover:underline"
          />
          {FOLDER_AGREEMENT_AFTER_WITHDRAW}
        </p>
      ) : null}
    </div>
  );
}
