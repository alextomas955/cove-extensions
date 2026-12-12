/**
 * The connected Whisparr's own health messages, listed beneath the setup checks.
 *
 * Says nothing while no instance is connected: the setup checklist above already names that.
 */
import { useQuery } from "@tanstack/react-query";
import { SectionCard, StatusText } from "@cove-extensions/ui-shared";

import { whisparrSyncGetWhisparrHealthOptions, type WhisparrHealthLevel } from "../wire";
import {
  HEALTH_DESCRIPTION,
  HEALTH_NO_ISSUES,
  HEALTH_TITLE,
  HEALTH_UNREADABLE,
  HEALTH_WIKI,
} from "./settingsCopy";

const KIND: Record<WhisparrHealthLevel, "error" | "warning" | "muted"> = {
  error: "error",
  warning: "warning",
  notice: "muted",
};

export function WhisparrHealthSection() {
  const query = useQuery(whisparrSyncGetWhisparrHealthOptions());
  const view = query.data;

  if (query.isPending || view?.outcome === "noInstanceConnected") return null;

  return (
    <SectionCard title={HEALTH_TITLE} description={HEALTH_DESCRIPTION}>
      {view === undefined || view.outcome === "didNotReachWhisparr" ? (
        <StatusText kind="error">{HEALTH_UNREADABLE}</StatusText>
      ) : view.messages.length === 0 ? (
        <StatusText kind="success">{HEALTH_NO_ISSUES}</StatusText>
      ) : (
        <ul className="list-none space-y-2">
          {view.messages.map((message) => (
            <li key={message.message} className="flex flex-wrap items-baseline gap-2">
              <StatusText kind={KIND[message.level]}>{message.message}</StatusText>
              {message.wikiUrl === null ? null : (
                <a
                  href={message.wikiUrl}
                  target="_blank"
                  rel="noreferrer"
                  className="text-xs text-accent hover:underline"
                >
                  {HEALTH_WIKI}
                </a>
              )}
            </li>
          ))}
        </ul>
      )}
    </SectionCard>
  );
}
