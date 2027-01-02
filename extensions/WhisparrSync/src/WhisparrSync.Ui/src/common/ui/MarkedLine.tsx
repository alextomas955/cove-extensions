/** The caller owns the live region, because a region has to be mounted before its text arrives. */
import type { ReactNode } from "react";
import { Check, CirclePause, Info, TriangleAlert } from "lucide-react";
import { hueColor, Spinner, useLightScheme } from "@cove-extensions/ui-shared";

import { LineText } from "./LineText";

export type LineMark = "busy" | "done" | "info" | "paused" | "problem";

type LineSize = "xs" | "sm";

const TEXT_CLASS: Record<LineSize, string> = { xs: "text-xs", sm: "text-sm" };

const MARK_CLASS: Record<LineSize, string> = {
  xs: "mt-0.5 h-3.5 w-3.5 shrink-0",
  sm: "mt-0.5 h-4 w-4 shrink-0",
};

export function MarkedLine({
  mark,
  sentence,
  figures,
  name,
  nameLink,
  whisparrBase,
  onFollow,
  size = "xs",
}: Readonly<{
  /** Null draws the sentence alone. */
  mark: LineMark | null;
  sentence: string;
  /** The words of the sentence that change while it stands. */
  figures?: string;
  /** A name that starts the sentence, or follows a colon or a full stop in it. */
  name?: string;
  /** The name as a link, in place of the plain name. */
  nameLink?: ReactNode;
  /** Known on the settings page only. */
  whisparrBase?: string;
  /** Called once a Cove place's page opens. */
  onFollow?: () => void;
  size?: LineSize;
}>) {
  return (
    <span className={`flex items-start gap-2 text-secondary ${TEXT_CLASS[size]}`}>
      {mark === null ? null : <Mark mark={mark} className={MARK_CLASS[size]} />}
      <span className="min-w-0" style={{ overflowWrap: "anywhere" }}>
        <LineText
          sentence={sentence}
          figures={figures}
          name={name}
          nameLink={nameLink}
          whisparrBase={whisparrBase}
          onFollow={onFollow}
        />
      </span>
    </span>
  );
}

export function Mark({ mark, className }: Readonly<{ mark: LineMark; className: string }>) {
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
    case "paused":
      return (
        <CirclePause
          className={className}
          style={{ color: hueColor("amber", light) }}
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
