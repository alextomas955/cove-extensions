import { ExternalLink } from "lucide-react";

import { OPENS_IN_A_NEW_TAB } from "../../common/ui/copy";
import { WHISPARRS_QUEUE } from "./stuckCopy";

export function WhisparrsQueueLink({
  whisparrBase,
  className,
}: Readonly<{ whisparrBase: string; className: string }>) {
  return (
    <a
      href={`${whisparrBase.replace(/\/$/, "")}/activity/queue`}
      target="_blank"
      rel="noreferrer"
      className={`inline-flex ${className}`}
    >
      {WHISPARRS_QUEUE}
      <ExternalLink className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
      <span className="sr-only"> {OPENS_IN_A_NEW_TAB}</span>
    </a>
  );
}
