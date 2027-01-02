/** The sticky offset clears Cove's own navbar. */
import { PreviewCard } from "./PreviewCard";
import type { PreviewSampleResult } from "../wire";
import { StatusText, Spinner } from "@cove-extensions/ui-shared";

interface LivePreviewPaneProps {
  preview: PreviewSampleResult[] | null;
  previewError: boolean;
}

export function LivePreviewPane({ preview, previewError }: Readonly<LivePreviewPaneProps>) {
  return (
    <div>
      <div className="space-y-4 rounded-2xl border border-border bg-surface p-5 shadow-[0_12px_30px_-20px_rgba(0,0,0,0.7)] lg:sticky lg:top-16">
        <div className="text-base font-semibold text-foreground">Live preview</div>
        {previewError ? (
          <StatusText kind="error">
            {preview == null
              ? "Couldn't load the preview. Change a setting to try again."
              : "Couldn't refresh the preview, so it may be out of date. Change a setting to try again."}
          </StatusText>
        ) : null}
        {preview != null ? (
          <div className="space-y-3">
            {preview.map((r) => (
              <PreviewCard key={r.sampleLabel} result={r} />
            ))}
          </div>
        ) : null}
        {preview == null && !previewError ? (
          // A failed refresh keeps the last preview. So null beside an error means that the first
          // request failed, and nothing is loading.
          <div className="flex items-center gap-2 text-sm text-secondary">
            <Spinner />
            Rendering preview…
          </div>
        ) : null}
      </div>
    </div>
  );
}
