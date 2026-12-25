/**
 * The accent box a notice stands in: its text, and beside it the controls that answer it. The
 * controls go under the text on a narrow screen.
 */
import type { ReactNode } from "react";

/** The class of the heading the box is named by. Its level is the page's to choose. */
export const NOTICE_TITLE_CLASS = "text-sm font-semibold text-foreground";

export function NoticeBox({
  titleId,
  text,
  children,
}: Readonly<{
  /** The id of the heading in `text`, which names the box. */
  titleId: string;
  text: ReactNode;
  children?: ReactNode;
}>) {
  return (
    <section
      aria-labelledby={titleId}
      className="flex flex-col gap-3 rounded-lg border border-accent/50 bg-accent/10 p-4 sm:flex-row sm:items-center sm:justify-between"
    >
      <div className="min-w-0 space-y-1 text-sm text-secondary">{text}</div>
      {children}
    </section>
  );
}
