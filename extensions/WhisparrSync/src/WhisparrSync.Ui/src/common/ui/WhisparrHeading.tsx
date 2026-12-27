import { WHISPARR_LOGO_NAME } from "./copy";
import { WhisparrLogo } from "./WhisparrLogo";

export function WhisparrHeading({ className }: Readonly<{ className: string }>) {
  return (
    <span className={`inline-flex items-center gap-1.5 ${className}`}>
      <WhisparrLogo className="h-4 w-4" />
      {WHISPARR_LOGO_NAME}
    </span>
  );
}
