/**
 * One sentence behind the mark that says what kind of answer it is. The caller owns the live
 * region it stands in, because a region has to be mounted before its text arrives.
 */
import { Check, Info, TriangleAlert } from "lucide-react";
import { hueColor, Spinner, useLightScheme } from "@cove-extensions/ui-shared";

import { PlaceSentence } from "./PlaceSentence";

export type LineMark = "busy" | "done" | "info" | "problem";

type LineSize = "xs" | "sm";

const TEXT_CLASS: Record<LineSize, string> = { xs: "text-xs", sm: "text-sm" };

const MARK_CLASS: Record<LineSize, string> = {
  xs: "mt-0.5 h-3.5 w-3.5 shrink-0",
  sm: "mt-0.5 h-4 w-4 shrink-0",
};

export function MarkedLine({
  mark,
  sentence,
  coveLinks,
  onFollow,
  size = "xs",
}: Readonly<{
  /** Null draws the sentence alone. */
  mark: LineMark | null;
  sentence: string;
  /** False for an account Cove shows no settings page to. */
  coveLinks?: boolean;
  /** Called once a Cove place's page opens. */
  onFollow?: () => void;
  size?: LineSize;
}>) {
  return (
    <span className={`flex items-start gap-2 text-secondary ${TEXT_CLASS[size]}`}>
      {mark === null ? null : <Mark mark={mark} className={MARK_CLASS[size]} />}
      <span className="min-w-0">
        <PlaceSentence sentence={sentence} coveLinks={coveLinks} onFollow={onFollow} />
      </span>
    </span>
  );
}

function Mark({ mark, className }: Readonly<{ mark: LineMark; className: string }>) {
  const light = useLightScheme();
  switch (mark) {
    case "busy":
      return <Spinner className={className} />;
    case "info":
      return <Info className={className} aria-hidden="true" />;
    case "done":
      return (
        <Check
          className={className}
          style={{ color: hueColor("green", light) }}
          aria-hidden="true"
        />
      );
    case "problem":
      return (
        <TriangleAlert
          className={className}
          style={{ color: hueColor("amber", light) }}
          aria-hidden="true"
        />
      );
  }
}
