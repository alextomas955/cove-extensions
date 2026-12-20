/**
 * The connected Whisparr's own health messages, as a block in the setup card.
 *
 * Draws nothing while no instance is connected or Whisparr reports no issue.
 */
import type { ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { TriangleAlert } from "lucide-react";
import { Button, CardSection, HueText, StatusText } from "@cove-extensions/ui-shared";

import { whisparrSyncGetWhisparrHealthOptions, type WhisparrHealthLevel } from "../wire";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { StateGlyph } from "../common/ui/StateGlyph";
import { IN_TEXT_LINK_CLASS } from "../common/ui/textRoles";
import { READ_IS_STALE, TRY_AGAIN, wikiLinkName } from "../common/ui/copy";
import { HEALTH_TITLE, HEALTH_UNREADABLE, HEALTH_WIKI } from "./settingsCopy";

const GLYPH_CLASS = "mt-0.5 h-3.5 w-3.5 shrink-0";

// A mark beside each level, so the level is not told by colour alone. The same marks as the setup
// checks: failed, warning, and a plain notice.
const LEVEL: Record<
  WhisparrHealthLevel,
  { kind: "error" | "warning" | "muted"; glyph: ReactNode }
> = {
  error: {
    kind: "error",
    glyph: (
      <HueText hue="red">
        <StateGlyph iconKey="ban" className={GLYPH_CLASS} />
      </HueText>
    ),
  },
  warning: {
    kind: "warning",
    glyph: (
      <HueText hue="amber">
        <TriangleAlert className={GLYPH_CLASS} aria-hidden="true" />
      </HueText>
    ),
  },
  notice: {
    kind: "muted",
    glyph: (
      <span className="text-secondary">
        <StateGlyph iconKey="circleAlert" className={GLYPH_CLASS} />
      </span>
    ),
  },
};

export function WhisparrHealthSection() {
  const query = useQuery(whisparrSyncGetWhisparrHealthOptions());
  const view = query.data;

  if (query.isPending || view?.outcome === "noInstanceConnected") return null;
  if (view?.outcome === "read" && view.messages.length === 0) return null;

  return (
    <CardSection title={HEALTH_TITLE} divided>
      {view === undefined || view.outcome === "didNotReachWhisparr" ? (
        <div className="flex flex-wrap items-center gap-3">
          <StatusText kind="error">{HEALTH_UNREADABLE}</StatusText>
          <Button
            variant="ghost"
            onClick={() => {
              void query.refetch();
            }}
          >
            {TRY_AGAIN}
          </Button>
        </div>
      ) : (
        <div className="space-y-2">
          {query.isError ? <RefusalNotice reason={READ_IS_STALE} /> : null}
          <ul className="list-none space-y-2">
            {view.messages.map((message) => (
              <li key={message.message} className="flex items-start gap-2">
                {LEVEL[message.level].glyph}
                <span>
                  <StatusText kind={LEVEL[message.level].kind}>{message.message}</StatusText>
                  {message.wikiUrl === null ? null : (
                    <>
                      {" "}
                      <a
                        href={message.wikiUrl}
                        target="_blank"
                        rel="noreferrer"
                        aria-label={wikiLinkName(message.message)}
                        className={`text-xs ${IN_TEXT_LINK_CLASS}`}
                      >
                        {HEALTH_WIKI}
                      </a>
                    </>
                  )}
                </span>
              </li>
            ))}
          </ul>
        </div>
      )}
    </CardSection>
  );
}
