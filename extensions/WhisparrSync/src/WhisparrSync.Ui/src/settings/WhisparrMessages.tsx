/**
 * The connected Whisparr's own health messages, as one line of the status card that opens. Setup
 * does not wait on them.
 *
 * Draws nothing while no instance is connected or Whisparr reports no issue.
 */
import type { ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { TriangleAlert } from "lucide-react";
import { Button, HueText, StatusText } from "@cove-extensions/ui-shared";

import { whisparrSyncGetWhisparrHealthOptions, type WhisparrHealthLevel } from "../wire";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { StateGlyph } from "../common/ui/StateGlyph";
import { IN_TEXT_LINK_CLASS } from "../common/ui/textRoles";
import { READ_IS_STALE, TRY_AGAIN, wikiLinkName } from "../common/ui/copy";
import { Disclosure } from "./Disclosure";
import {
  HEALTH_LEAD,
  HEALTH_STATUS_PAGE,
  HEALTH_UNREADABLE,
  HEALTH_WIKI,
  healthSummary,
} from "./settingsCopy";

const GLYPH_CLASS = "mt-0.5 h-4 w-4 shrink-0";

// The same marks as the setup checks: failed, warning, and a plain notice.
const LEVEL_GLYPH: Record<WhisparrHealthLevel, ReactNode> = {
  error: (
    <HueText hue="red">
      <StateGlyph iconKey="ban" className={GLYPH_CLASS} />
    </HueText>
  ),
  warning: (
    <HueText hue="amber">
      <TriangleAlert className={GLYPH_CLASS} aria-hidden="true" />
    </HueText>
  ),
  notice: (
    <span className="text-secondary">
      <StateGlyph iconKey="circleAlert" className={GLYPH_CLASS} />
    </span>
  ),
};

export function WhisparrMessages({
  whisparrBase,
}: Readonly<{
  /** Where a browser opens Whisparr, so its status page is a link. */
  whisparrBase: string;
}>) {
  const query = useQuery(whisparrSyncGetWhisparrHealthOptions());
  const view = query.data;

  if (query.isPending || view?.outcome === "noInstanceConnected") return null;
  if (view === undefined || view.outcome === "didNotReachWhisparr") {
    return (
      <div className="flex flex-wrap items-center gap-3">
        <StatusText kind="error" size="sm">
          {HEALTH_UNREADABLE}
        </StatusText>
        <Button
          variant="ghost"
          onClick={() => {
            void query.refetch();
          }}
        >
          {TRY_AGAIN}
        </Button>
      </div>
    );
  }
  if (view.messages.length === 0) return null;

  return (
    <>
      {query.isError ? <RefusalNotice reason={READ_IS_STALE} coveLinks /> : null}
      <Disclosure
        summary={healthSummary(view.messages.length)}
        icon={
          view.messages.every(({ level }) => level === "notice") ? null : (
            <HueText hue="amber">
              <TriangleAlert className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
            </HueText>
          )
        }
      >
        <div className="space-y-3 text-sm">
          <p className="text-secondary">{HEALTH_LEAD}</p>
          <ul className="list-none space-y-2">
            {view.messages.map((message) => (
              <li key={message.message} className="flex items-start gap-2">
                {LEVEL_GLYPH[message.level]}
                <span className="min-w-0 break-words text-foreground">
                  <span>{message.message}</span>
                  {message.wikiUrl === null ? null : (
                    <>
                      {" "}
                      <a
                        href={message.wikiUrl}
                        target="_blank"
                        rel="noreferrer"
                        aria-label={wikiLinkName(message.message)}
                        className={IN_TEXT_LINK_CLASS}
                      >
                        {HEALTH_WIKI}
                      </a>
                    </>
                  )}
                </span>
              </li>
            ))}
          </ul>
          <p className="text-secondary">
            <PlaceSentence sentence={HEALTH_STATUS_PAGE} whisparrBase={whisparrBase} coveLinks />
          </p>
        </div>
      </Disclosure>
    </>
  );
}
