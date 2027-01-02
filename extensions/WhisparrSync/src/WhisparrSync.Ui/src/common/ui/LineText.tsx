/** The text of a line: what a run came to, and each reason that its job states on a line of its own. */
import type { ReactNode } from "react";

import { MORE_REASONS } from "./copy";
import { PlaceSentence } from "./PlaceSentence";

const MOST_REASONS = 2;

/** A name in a sentence. It can also be a word that stands elsewhere in the same sentence. */
export interface NameInSentence {
  readonly text: string;
  /** What stands right before it. Empty for a name that starts the sentence. */
  readonly after: "" | ": " | ". ";
}

export function LineText({
  sentence,
  figures,
  name,
  nameLink,
  ...places
}: Readonly<{
  /** A line break separates the reasons. */
  sentence: string;
  /**
   * The words of it that change while it stands. A screen reader reads out a change of the other
   * words, and not one of these.
   */
  figures?: string;
  /** Drawn apart from the rest of the sentence. */
  name?: NameInSentence;
  /** The name as a link, in place of the plain name. */
  nameLink?: ReactNode;
  /** Known on the settings page only. */
  whisparrBase?: string;
  /** For an overlay Cove does not unmount with the page. */
  onFollow?: () => void;
}>) {
  if (figures !== undefined) {
    const [before, after] = sentence.split(figures);
    return (
      <>
        {before}
        <span aria-live="off">{figures}</span>
        {after}
      </>
    );
  }

  if (name !== undefined) {
    const at = sentence.indexOf(`${name.after}${name.text}`) + name.after.length;
    return (
      <>
        {sentence.slice(0, at)}
        {nameLink ?? <span className="font-medium text-foreground">{name.text}</span>}
        <PlaceSentence sentence={sentence.slice(at + name.text.length)} {...places} />
      </>
    );
  }

  const [said, ...reasons] = sentence.split("\n");
  const shown =
    reasons.length > MOST_REASONS ? [...reasons.slice(0, MOST_REASONS), MORE_REASONS] : reasons;
  return (
    <>
      <PlaceSentence sentence={said} {...places} />
      {shown.map((reason) => (
        <span key={reason} className="mt-1 block">
          <PlaceSentence sentence={reason} {...places} />
        </span>
      ))}
    </>
  );
}
