/** Amber is for a problem and accent for information. */
import { useId, type ReactNode } from "react";
import { Info, TriangleAlert } from "lucide-react";
import { hueColor, hueFrame, useLightScheme } from "@cove-extensions/ui-shared";

import { NOTICE_TITLE_CLASS } from "./NoticeBox";
import { PlaceSentence } from "./PlaceSentence";

export interface NoticeText {
  readonly title: string;
  /** What Whisparr wrote, in a paragraph before the body. It can hold a long path. */
  readonly quoted?: string;
  readonly body: string | null;
}

/** The first sentence heads the box, and the rest explains. */
export function noticeTextOf(reason: string): NoticeText {
  const end = reason.indexOf(". ");
  return end === -1
    ? { title: reason.replace(/\.$/, ""), body: null }
    : { title: reason.slice(0, end), body: reason.slice(end + 2) };
}

export function Notice({
  tone,
  text,
  wide = false,
  heading: Heading = "h4",
  onFollow,
  children,
}: Readonly<{
  tone: "problem" | "info";
  /** The body can be drawn by the caller, for a link that `PlaceSentence` does not know. */
  text: Omit<NoticeText, "body"> & { readonly body: ReactNode };
  /** Drawn across a page of its own: the control stands beside the text where there is room. */
  wide?: boolean;
  heading?: "h2" | "h3" | "h4" | "h5";
  /** For an overlay Cove does not unmount with the page. */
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
          {text.quoted === undefined ? null : (
            <p className="text-sm text-secondary" style={{ overflowWrap: "anywhere" }}>
              {text.quoted}
            </p>
          )}
          {text.body === null ? null : (
            <p className="text-sm text-secondary">
              {typeof text.body === "string" ? (
                <PlaceSentence sentence={text.body} onFollow={onFollow} />
              ) : (
                text.body
              )}
            </p>
          )}
        </div>
      </div>
      {children}
    </section>
  );
}
