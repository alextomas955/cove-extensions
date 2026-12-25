/**
 * The dashboard widget: what Whisparr's queue holds and when the last import arrived, or the one
 * notice that stands in their place while Whisparr Sync cannot work.
 *
 * Drawn as Cove draws its own Home sections: a heading row with a quiet link on the right, and the
 * content under it with no card around it.
 */
import { useId, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { Button, HueText, StatusText } from "@cove-extensions/ui-shared";
import { navigateToUrl } from "@cove/runtime/components";

import {
  whisparrSyncGetActivityOptions,
  whisparrSyncGetSetupCheckOptions,
  type WhisparrActivityView,
} from "../wire";
import { useReconnectPoll } from "../common/lib/useReconnectPoll";
import {
  useCanOpenSettings,
  useSetupReadAgain,
  useSetupReadiness,
} from "../common/lib/useSetupReadiness";
import { retryUnlessRefused } from "../common/lib/wireErrors";
import { DisabledControl } from "../common/ui/DisabledControl";
import { Notice, noticeTextOf, type NoticeText } from "../common/ui/Notice";
import { InAppLink } from "../common/ui/PlaceSentence";
import {
  COULD_NOT_REACH_WHISPARR,
  SETTINGS_HREF,
  SETUP_COULD_NOT_BE_READ_ELSEWHERE,
  SETUP_IS_BEING_CHECKED,
  SETUP_NEEDS_VIDEOS_VIEW,
  TRY_AGAIN,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { describeInstant } from "./relativeTimeLogic";
import { renamingNotice } from "./renamingLogic";
import { useNow } from "./useNow";
import {
  WIDGET_LAST_IMPORT,
  WIDGET_NO_IMPORT,
  WIDGET_NOT_CONNECTED,
  WIDGET_NOT_READ,
  WIDGET_OPEN_SETTINGS,
  WIDGET_QUEUE,
  WIDGET_RENAMING_TURNED_OFF,
  WIDGET_SETUP,
  WIDGET_SETUP_NOT_FINISHED,
  WIDGET_TITLE,
  WIDGET_VALUE_PENDING,
  widgetCheckFailed,
  widgetQueueValue,
} from "./settingsCopy";

// The look of the "View All" link in Cove's own Home section headers.
const HEADER_LINK_CLASS =
  "inline-flex min-h-9 shrink-0 items-center whitespace-nowrap rounded-md px-2 text-sm text-muted hover:text-accent sm:min-h-0 sm:px-0 sm:text-xs";

const PENDING = <span className="text-muted">{WIDGET_VALUE_PENDING}</span>;
const NOT_READ = <HueText hue="amber">{WIDGET_NOT_READ}</HueText>;

export function WhisparrDashboardWidget() {
  const headingId = useId();
  const setupReason = useSetupReadiness(widgetCheckFailed);
  const setup = useQuery({
    ...whisparrSyncGetSetupCheckOptions(),
    retry: retryUnlessRefused,
  }).data;
  const setupAgain = useSetupReadAgain();
  // An unread queue is shown only once every setup check passes, so only then is it read again.
  const reconnectPoll = useReconnectPoll<WhisparrActivityView>(
    (state) =>
      setupReason === null && (state.status === "error" || state.data?.queueCount === null),
  );
  const activity = useQuery({
    ...whisparrSyncGetActivityOptions(),
    refetchInterval: reconnectPoll,
  });
  const canOpenSettings = useCanOpenSettings();
  const now = useNow();
  const view = activity.data;

  const checking = setupReason === SETUP_IS_BEING_CHECKED;
  const refused = setupReason === SETUP_NEEDS_VIDEOS_VIEW;
  // An unread setup is not known to be unfinished.
  const unread = setupReason === SETUP_COULD_NOT_BE_READ_ELSEWHERE;
  const failed = setupReason !== null && !checking && !refused && !unread;
  const connection = failed
    ? setup?.items.find((item) => item.kind === "connection" && item.state === "failed")
    : undefined;
  const unreachable = connection?.reason === "unreachable";

  let body: ReactNode;
  if (refused) {
    body = <p className="text-sm text-secondary">{setupReason}</p>;
  } else if (unreachable) {
    body = (
      <WidgetNotice text={noticeTextOf(COULD_NOT_REACH_WHISPARR)}>
        <DisabledControl
          name={TRY_AGAIN}
          variant="ghost"
          reason={setupAgain.pending ? WAITING_FOR_WHISPARR : null}
          busy={setupAgain.pending}
          onClick={() => {
            setupAgain.readAgain(() => {
              void activity.refetch();
            });
          }}
        />
      </WidgetNotice>
    );
  } else if (failed) {
    body = (
      <WidgetNotice
        text={
          connection?.reason === "notConfigured"
            ? { title: WIDGET_NOT_CONNECTED, body: null }
            : { title: WIDGET_SETUP_NOT_FINISHED, body: setupReason }
        }
      >
        {canOpenSettings ? (
          <Button
            onClick={() => {
              void navigateToUrl(SETTINGS_HREF);
            }}
          >
            {WIDGET_OPEN_SETTINGS}
          </Button>
        ) : null}
      </WidgetNotice>
    );
  } else {
    let queue: ReactNode = PENDING;
    let lastImport: ReactNode = PENDING;
    // Values drawn before the setup answers could be replaced by a notice a moment later.
    if (view !== undefined && !checking) {
      queue = view.queueCount === null ? NOT_READ : widgetQueueValue(view.queueCount);
      lastImport =
        view.lastImportAtUtc === null
          ? WIDGET_NO_IMPORT
          : (describeInstant(view.lastImportAtUtc, now) ?? view.lastImportAtUtc);
    } else if (activity.isError && !checking) {
      queue = NOT_READ;
      lastImport = NOT_READ;
    }
    const renaming = setupReason === null ? (setup?.renaming ?? null) : null;
    body = (
      <>
        <dl className="flex flex-wrap gap-x-6 gap-y-1">
          {unread ? <Value label={WIDGET_SETUP}>{NOT_READ}</Value> : null}
          <Value label={WIDGET_QUEUE}>{queue}</Value>
          <Value label={WIDGET_LAST_IMPORT}>{lastImport}</Value>
        </dl>
        {renamingNotice(renaming) === "renamerNames" ? (
          <p>
            <StatusText kind="muted">{WIDGET_RENAMING_TURNED_OFF}</StatusText>
          </p>
        ) : null}
      </>
    );
  }

  return (
    <section aria-labelledby={headingId}>
      {/* Cove's Home section header insets its row by `px-1`. */}
      <div className="mb-2 flex flex-wrap items-center justify-between gap-x-3 px-1">
        <h2 id={headingId} className="min-w-0 truncate text-base font-semibold text-foreground">
          {WIDGET_TITLE}
        </h2>
        {/* A notice about the setup carries its own way there. */}
        {canOpenSettings && !refused && (!failed || unreachable) ? (
          <InAppLink href={SETTINGS_HREF} className={HEADER_LINK_CLASS}>
            {WIDGET_OPEN_SETTINGS}
          </InAppLink>
        ) : null}
      </div>
      <div className="space-y-2 px-1">{body}</div>
    </section>
  );
}

function WidgetNotice({ text, children }: Readonly<{ text: NoticeText; children: ReactNode }>) {
  return (
    <Notice tone="problem" text={text} coveLinks={false} heading="h3">
      {children}
    </Notice>
  );
}

function Value({ label, children }: Readonly<{ label: string; children: ReactNode }>) {
  return (
    <div className="flex items-baseline gap-2">
      <dt className="text-sm text-secondary">{label}</dt>
      <dd className="text-sm text-foreground">{children}</dd>
    </div>
  );
}
