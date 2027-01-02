/** A scene of the metadata source has no page in Cove, so its cover and its title lead to the source. */
import type { ReactNode } from "react";
import { ExternalLink, Film } from "lucide-react";
import { CoverImage } from "@cove/runtime/components";

function openSceneName(title: string, provider: string): string {
  return `Open ${title} at ${provider}`;
}

// The name is stated because the title does not say where the link leads. A source that named no
// address leaves the children unwrapped.
export function AtTheSource({
  url,
  title,
  provider,
  hidden = false,
  inSentence = false,
  className,
  mark,
  children,
}: Readonly<{
  url: string | null;
  title: string;
  provider: string;
  /** Kept out of the tab order and the accessibility tree, for a second link to one address. */
  hidden?: boolean;
  /** The title is part of a sentence, which a stated name would interrupt. */
  inSentence?: boolean;
  className: string;
  /** Drawn after the children, only where there is a link. */
  mark?: ReactNode;
  children: ReactNode;
}>) {
  if (url === null) {
    return children;
  }

  const name = openSceneName(title, provider);

  return (
    <a
      href={url}
      target="_blank"
      rel="noreferrer"
      aria-hidden={hidden ? "true" : undefined}
      tabIndex={hidden ? -1 : undefined}
      aria-label={hidden || inSentence ? undefined : name}
      title={name}
      className={className}
    >
      {children}
      {mark}
    </a>
  );
}

/** After a title, for a link that leaves Cove. It stays on the line of the last word. */
export function LinkMark({ size = "h-3.5 w-3.5" }: Readonly<{ size?: string }>) {
  return (
    // Not selectable, so a copied title has no invisible character at its end.
    <span aria-hidden="true" className="whitespace-nowrap" style={{ userSelect: "none" }}>
      {"\u2060"}
      <ExternalLink className={`ml-1 inline text-muted ${size}`} />
    </span>
  );
}

export function SceneCover({
  coverUrl,
  title,
}: Readonly<{ coverUrl: string | null; title: string }>) {
  if (coverUrl === null) {
    return (
      <div
        role="img"
        aria-label={title}
        className="flex h-full w-full items-center justify-center bg-card"
      >
        <Film className="h-8 w-8 text-muted" aria-hidden="true" />
      </div>
    );
  }

  return <CoverImage src={coverUrl} alt={title} loading="lazy" className="h-full w-full" />;
}
