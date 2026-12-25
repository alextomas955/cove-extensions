/**
 * A tinted box for one thing the reader has to know: a heading, what it means or how to fix it, and
 * at most one control that answers it. Amber is for a problem and accent for information.
 */
import { useId, type ReactNode } from "react";
import { Info, TriangleAlert } from "lucide-react";
import { hueColor, hueFrame, useLightScheme } from "@cove-extensions/ui-shared";

import { NOTICE_TITLE_CLASS } from "./NoticeBox";
import { PlaceSentence } from "./PlaceSentence";

export interface NoticeText {
  readonly title: string;
  readonly body: string | null;
}

/** A stated reason as a notice reads it: its first sentence heads the box, and the rest explains. */
export function noticeTextOf(reason: string): NoticeText {
  const end = reason.indexOf(". ");
  return end === -1
    ? { title: reason.replace(/\.$/, ""), body: null }
    : { title: reason.slice(0, end), body: reason.slice(end + 2) };
}

export function Notice({
  tone,
  text,
  coveLinks,
  wide = false,
  heading: Heading = "h4",
  onFollow,
  children,
}: Readonly<{
  tone: "problem" | "info";
  text: NoticeText;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
  /** Drawn across a page of its own: the control stands beside the text where there is room. */
  wide?: boolean;
  heading?: "h2" | "h3" | "h4";
  /** Called once a Cove place's page opens, for an overlay the host does not unmount with the page. */
  onFollow?: () => void;
  children?: ReactNode;
}>) {
  const titleId = useId();
  const light = useLightScheme();
  const problem = tone === "problem";
  const Icon = problem ? TriangleAlert : Info;

  return (
    <section
      aria-labelledby={titleId}
      className={`${wide ? "flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between" : "space-y-3"} rounded-lg border p-3 ${problem ? "" : "border-accent/50 bg-accent/10"}`}
      style={problem ? hueFrame("amber", light) : undefined}
    >
      <div className="flex items-start gap-2">
        <Icon
          className={`mt-0.5 h-4 w-4 shrink-0 ${problem ? "" : "text-accent"}`}
          style={problem ? { color: hueColor("amber", light) } : undefined}
          aria-hidden="true"
        />
        <div className="min-w-0 space-y-1">
          <Heading id={titleId} className={NOTICE_TITLE_CLASS}>
            {text.title}
          </Heading>
          {text.body === null ? null : (
            <p className="text-sm text-secondary">
              <PlaceSentence sentence={text.body} coveLinks={coveLinks} onFollow={onFollow} />
            </p>
          )}
        </div>
      </div>
      {children}
    </section>
  );
}
