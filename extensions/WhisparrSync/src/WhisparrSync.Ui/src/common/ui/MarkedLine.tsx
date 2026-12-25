/**
 * One small sentence behind the mark that says what kind of answer it is. The caller owns the live
 * region it stands in, because a region has to be mounted before its text arrives.
 */
import { Check, Info, TriangleAlert } from "lucide-react";
import { hueColor, Spinner, useLightScheme } from "@cove-extensions/ui-shared";

import { PlaceSentence } from "./PlaceSentence";

export type LineMark = "busy" | "done" | "info" | "problem";

const MARK_CLASS = "mt-0.5 h-3.5 w-3.5 shrink-0";

export function MarkedLine({
  mark,
  sentence,
  coveLinks,
  onFollow,
}: Readonly<{
  /** Null draws the sentence alone. */
  mark: LineMark | null;
  sentence: string;
  /** False for an account Cove shows no settings page to. */
  coveLinks?: boolean;
  /** Called once a Cove place's page opens. */
  onFollow?: () => void;
}>) {
  return (
    <span className="flex items-start gap-2 text-xs text-secondary">
      {mark === null ? null : <Mark mark={mark} />}
      <span className="min-w-0">
        <PlaceSentence sentence={sentence} coveLinks={coveLinks} onFollow={onFollow} />
      </span>
    </span>
  );
}

function Mark({ mark }: Readonly<{ mark: LineMark }>) {
  const light = useLightScheme();
  switch (mark) {
    case "busy":
      return <Spinner className={MARK_CLASS} />;
    case "info":
      return <Info className={MARK_CLASS} aria-hidden="true" />;
    case "done":
      return (
        <Check
          className={MARK_CLASS}
          style={{ color: hueColor("green", light) }}
          aria-hidden="true"
        />
      );
    case "problem":
      return (
        <TriangleAlert
          className={MARK_CLASS}
          style={{ color: hueColor("amber", light) }}
          aria-hidden="true"
        />
      );
  }
}
