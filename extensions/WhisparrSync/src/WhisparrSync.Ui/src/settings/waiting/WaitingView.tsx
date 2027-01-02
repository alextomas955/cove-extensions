/** Everything that waits for the user, in place of the settings. */
import { useId, useState } from "react";
import { ArrowDown, ArrowLeft } from "lucide-react";
import { Button } from "@cove-extensions/ui-shared";

import { counted } from "../../common/ui/copy";
import { Mark } from "../../common/ui/MarkedLine";
import { ImportFilesSection } from "../not-imported-files/ImportFilesSection";
import { useImportFiles } from "../not-imported-files/useImportFiles";
import { BACK_TO_SETTINGS } from "../settingsCopy";
import { StuckDownloadsSection } from "../stuck-downloads/StuckDownloadsSection";
import { useStuckDownloads } from "../stuck-downloads/useStuckDownloads";
import { useKeptFocus } from "../useKeptFocus";
import { filesWaiting } from "./amount";
import { closeSettingsView } from "./settingsView";
import { filesNotImported, WAITING_ALL_DONE, WAITING_LISTS, WAITING_TITLE } from "./waitingCopy";

const DOWNLOADS_ID = "whisparr-waiting-downloads";
const FILES_ID = "whisparr-waiting-files";

export function WaitingView({
  whisparrBase,
  isConnected,
}: Readonly<{
  whisparrBase: string;
  /** False on the first run, where no download can wait. */
  isConnected: boolean;
}>) {
  const titleId = useId();
  const downloads = useStuckDownloads(isConnected);
  const files = useImportFiles();
  // The button that opened the page is gone, and a dismissed list takes its own button with it.
  const header = useKeptFocus<HTMLElement>(true, files.dismissPress.kind === "answered");

  const filesAmount = filesWaiting({
    files: files.listed,
    hasUnlistedFiles: files.hasUnlistedFiles,
  });
  const waits = downloads.count + filesAmount.count > 0;
  const [waited, setWaited] = useState(false);
  if (waits && !waited) setWaited(true);
  const isEmpty =
    !waits && ![downloads, files].some(({ isPending, notRead }) => isPending || notRead);
  // A page that opens with nothing to do says what an empty list of downloads means.
  const explainsNoDownload = isEmpty && !waited && isConnected;
  const isDeciding = downloads.isDeciding || files.retrying !== null;
  const isDone = isEmpty && !explainsNoDownload && !isDeciding;

  return (
    <div className="space-y-4">
      <div>
        <button
          type="button"
          className="inline-flex min-h-11 items-center gap-1 rounded-md pr-2 text-sm text-secondary transition hover:text-foreground sm:min-h-0 sm:rounded-none sm:pr-0"
          onClick={closeSettingsView}
        >
          <ArrowLeft className="h-4 w-4" aria-hidden="true" /> {BACK_TO_SETTINGS}
        </button>
      </div>
      <section aria-labelledby={titleId} className="space-y-6">
        <header ref={header} tabIndex={-1} className="outline-none">
          <h3 id={titleId} className="text-lg font-semibold text-foreground">
            {WAITING_TITLE}
          </h3>
          {downloads.count > 0 && filesAmount.count > 0 && (
            <nav aria-label={WAITING_LISTS} className="mt-1 flex flex-wrap gap-x-4">
              <ListLink id={DOWNLOADS_ID} text={counted(downloads.count, "download")} />
              <ListLink id={FILES_ID} text={filesNotImported(filesAmount)} />
            </nav>
          )}
        </header>
        <div className="space-y-8">
          {(downloads.isPending ||
            downloads.notRead ||
            downloads.rows.length > 0 ||
            explainsNoDownload) && (
            <StuckDownloadsSection
              id={DOWNLOADS_ID}
              downloads={downloads}
              whisparrBase={whisparrBase}
            />
          )}
          {(files.isPending ||
            files.notRead ||
            files.rows.length > 0 ||
            files.hasUnlistedFiles) && (
            <ImportFilesSection id={FILES_ID} files={files} whisparrBase={whisparrBase} />
          )}
        </div>
        <div className="flex flex-wrap items-center justify-between gap-3">
          <p
            role="status"
            aria-live="polite"
            className="flex items-center gap-2 text-sm font-medium text-foreground"
          >
            {isDone && (
              <>
                <Mark mark="done" className="h-4 w-4 shrink-0" />
                {WAITING_ALL_DONE}
              </>
            )}
          </p>
          {isDone && (
            <Button variant="ghost" onClick={closeSettingsView}>
              {BACK_TO_SETTINGS}
            </Button>
          )}
        </div>
      </section>
    </div>
  );
}

function ListLink({ id, text }: Readonly<{ id: string; text: string }>) {
  return (
    <a
      href={`#${id}`}
      className="inline-flex min-h-11 items-center gap-1 text-sm text-accent hover:underline sm:min-h-0"
      onClick={(event) => {
        // Cove's router would take the changed address for a move to another page.
        event.preventDefault();
        const list = document.getElementById(id);
        list?.scrollIntoView({ block: "start" });
        list?.focus({ preventScroll: true });
      }}
    >
      {text}
      <ArrowDown className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
    </a>
  );
}
