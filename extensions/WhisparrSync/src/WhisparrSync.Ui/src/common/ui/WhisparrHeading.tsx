/**
 * The Whisparr mark and the word "Whisparr", as the heading of a panel, a row or a menu.
 *
 * The mark carries the same accessible name as the word, so it is hidden and the word alone is
 * announced.
 */
import { WHISPARR_LOGO_NAME } from "./copy";
import { WhisparrLogo } from "./WhisparrLogo";

export function WhisparrHeading({ className }: Readonly<{ className: string }>) {
  return (
    <span className={`inline-flex items-center gap-1.5 ${className}`}>
      <span aria-hidden="true" className="flex">
        <WhisparrLogo className="h-4 w-4" />
      </span>
      {WHISPARR_LOGO_NAME}
    </span>
  );
}
