/**
 * The row of the connection card that holds every library path: what they come to while it is
 * closed, and the list itself while it is open.
 */
import { useState, type ReactNode } from "react";
import { Spinner, StatusText, SUBTITLE_CLASS } from "@cove-extensions/ui-shared";

import type { FolderAgreementRootLine } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { READ_IS_STALE, TRY_AGAIN } from "../common/ui/copy";
import { FolderList, ROW_LINE_PX } from "./FolderAgreementSection";
import {
  FOLDER_AGREEMENT_READING,
  FOLDER_AGREEMENT_UNREADABLE,
  LIBRARY_PATHS_HIDE,
  LIBRARY_PATHS_LEAD,
  LIBRARY_PATHS_SHOW,
  LIBRARY_PATHS_TITLE,
  libraryPathsNeedAPath,
  libraryPathsNeedAVideo,
} from "./settingsCopy";
import { summaryOf } from "./folderAgreementLogic";
import type { UseFolderAgreement } from "./useFolderAgreement";
import { useKeptFocus } from "./useKeptFocus";
import { FolderNeedPill } from "./FolderNeedPill";
import { RemovedRowAnswer } from "./FolderAnswer";

export function LibraryPathsRow({
  folders,
  asked,
  checkAgainOffered,
  open,
  onOpen,
}: Readonly<{
  folders: UseFolderAgreement;
  /** The folders the setup card asks a path for, which take it there. */
  asked: readonly FolderAgreementRootLine[];
  /** Whether the page has a Check again control, which some sentences send the reader to. */
  checkAgainOffered: boolean;
  open: boolean;
  onOpen: (open: boolean) => void;
}>) {
  const lines = folders.view?.roots ?? [];
  const region = deriveAsyncRegionState(folders.read);
  const action = open ? LIBRARY_PATHS_HIDE : LIBRARY_PATHS_SHOW;
  const listed = open && lines.length > 0;
  // Try again goes away once the list is read again. The first read replaced no button.
  const [retried, setRetried] = useState(false);
  const rereads = retried && region.status !== "failed";
  const value = useKeptFocus(rereads, rereads);

  return (
    <div className="border-t border-border py-3">
      <div className="grid grid-cols-1 items-center gap-x-6 gap-y-0.5 sm:grid-cols-3">
        <h4 className={`break-all ${SUBTITLE_CLASS}`}>{LIBRARY_PATHS_TITLE}</h4>
        <div
          ref={value}
          tabIndex={-1}
          className="flex min-w-0 items-center justify-between gap-3 outline-none sm:col-span-2"
          style={{ minHeight: ROW_LINE_PX }}
        >
          <AsyncRegion
            state={region}
            reading={
              <div className="flex min-w-0 items-center gap-x-3">
                <Spinner />
                <span className="py-1 text-sm text-secondary">{FOLDER_AGREEMENT_READING}</span>
              </div>
            }
            failed={
              <>
                <p role="alert" className="py-1">
                  <StatusText kind="error" size="sm">
                    {FOLDER_AGREEMENT_UNREADABLE}
                  </StatusText>
                </p>
                <RowAction
                  label={`${TRY_AGAIN}: ${LIBRARY_PATHS_TITLE}`}
                  onClick={() => {
                    setRetried(true);
                    folders.readAgain();
                  }}
                >
                  {TRY_AGAIN}
                </RowAction>
              </>
            }
            content={
              <>
                <div className="flex min-w-0 flex-wrap items-center gap-x-3 gap-y-1">
                  {listed ? (
                    <Line sentence={LIBRARY_PATHS_LEAD} />
                  ) : (
                    <Summary lines={lines} checkAgainOffered={checkAgainOffered} />
                  )}
                </div>
                {lines.length > 0 && (
                  <RowAction
                    label={`${action} ${LIBRARY_PATHS_TITLE}`}
                    expanded={open}
                    onClick={() => {
                      onOpen(!open);
                    }}
                  >
                    {action}
                  </RowAction>
                )}
              </>
            }
            // Unreachable: an answer that holds no folder is content, which the summary states.
            empty={null}
          />
        </div>
      </div>
      {region.outage && (
        <div className="grid grid-cols-1 gap-x-6 sm:grid-cols-3">
          <div className="hidden sm:block" />
          <div className="min-w-0 py-1 sm:col-span-2">
            <RefusalNotice reason={READ_IS_STALE} coveLinks />
          </div>
        </div>
      )}
      {listed && (
        <div className="pt-3">
          <FolderList
            folders={folders}
            lines={lines}
            asked={asked}
            checkAgainOffered={checkAgainOffered}
          />
        </div>
      )}
      {open && <RemovedRowAnswer folders={folders} lines={lines} />}
    </div>
  );
}

function Summary({
  lines,
  checkAgainOffered,
}: Readonly<{ lines: readonly FolderAgreementRootLine[]; checkAgainOffered: boolean }>) {
  const summary = summaryOf(lines, checkAgainOffered);
  if (summary.kind === "states") return <Line sentence={summary.sentence} />;
  const { paths, videos } = summary;
  return (
    <>
      {paths > 0 && (
        <FolderNeedPill need="needsPath">{libraryPathsNeedAPath(paths)}</FolderNeedPill>
      )}
      {videos > 0 && (
        <FolderNeedPill need="needsScannedVideo">{libraryPathsNeedAVideo(videos)}</FolderNeedPill>
      )}
    </>
  );
}

function Line({ sentence }: Readonly<{ sentence: string }>) {
  return (
    <p className="min-w-0 break-words py-1 text-sm text-secondary">
      <PlaceSentence sentence={sentence} coveLinks />
    </p>
  );
}

function RowAction({
  label,
  expanded,
  onClick,
  children,
}: Readonly<{
  label: string;
  /** Left out for a control that opens nothing. */
  expanded?: boolean;
  onClick: () => void;
  children: ReactNode;
}>) {
  return (
    <button
      type="button"
      aria-label={label}
      aria-expanded={expanded}
      className="shrink-0 py-1 text-sm text-accent hover:underline"
      onClick={onClick}
    >
      {children}
    </button>
  );
}
