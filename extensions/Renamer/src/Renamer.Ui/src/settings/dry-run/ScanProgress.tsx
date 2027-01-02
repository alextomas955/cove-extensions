import { ProgressBar } from "@cove-extensions/ui-shared";

import type { ScanDisplay } from "./useLibraryScan";

export function ScanProgress({ display }: Readonly<{ display: ScanDisplay }>) {
  return (
    <div className="flex flex-col gap-2 py-8 text-sm text-secondary">
      <ProgressBar percent={display.percent} label="Dry run progress" />
      <div className="flex items-center justify-between gap-3">
        <span>{display.line}</span>
        {display.eta && !display.finalizing ? (
          <span className="text-secondary">{display.eta}</span>
        ) : null}
      </div>
    </div>
  );
}
