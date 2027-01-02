/** The text of a line: what a run came to, and each reason that its job states on a line of its own. */
import { MORE_REASONS } from "./copy";
import { PlaceSentence } from "./PlaceSentence";

const MOST_REASONS = 2;

export function LineText({
  sentence,
  figures,
  ...places
}: Readonly<{
  /** A line break separates the reasons. */
  sentence: string;
  /**
   * The words of it that change while it stands. A screen reader reads out a change of the other
   * words, and not one of these.
   */
  figures?: string;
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
