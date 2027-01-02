import { useId } from "react";

import { StatusText } from "@cove-extensions/ui-shared";

import type { PreviewSampleResult, PreviewSampleWarning } from "../wire";

const MESSAGES: Record<PreviewSampleWarning, (sample: PreviewSampleResult) => string> = {
  empty: () => "⚠ The new name is empty.",
  sanitized: () => "⚠ Some characters were removed or replaced.",
  lengthReduced: ({ droppedFields }) =>
    droppedFields.length > 0
      ? `⚠ Shortened to fit the path limit. Dropped: ${droppedFields.join(", ")}.`
      : "⚠ Shortened to fit the path limit.",
  gatingSkip: () => "⚠ Skipped: a required field is empty.",
};

export function PreviewCard({ result }: Readonly<{ result: PreviewSampleResult }>) {
  const labelId = useId();
  return (
    <figure
      aria-labelledby={labelId}
      className="break-words rounded-xl border border-border bg-card p-4"
    >
      <figcaption
        id={labelId}
        className="mb-2 text-xs font-medium uppercase tracking-wide text-secondary"
      >
        {result.sampleLabel}
      </figcaption>

      <div className="font-mono text-sm text-secondary line-through">{result.oldName}</div>
      {result.folder.length > 0 ? (
        <div className="mt-2 font-mono text-xs text-secondary">
          {result.folder.replaceAll("/", " / ")} /
        </div>
      ) : null}
      <div className="font-mono text-sm font-semibold text-foreground">{result.newName}</div>

      {result.flags.length > 0 ? (
        <div className="mt-2 space-y-1">
          {result.flags.map((f) => (
            <p key={f} className="text-xs">
              <StatusText kind="warning">{MESSAGES[f](result)}</StatusText>
            </p>
          ))}
        </div>
      ) : null}
    </figure>
  );
}
