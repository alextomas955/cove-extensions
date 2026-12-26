/**
 * The dashboard widget: what Whisparr's queue holds and when the last import arrived, or the one
 * notice that stands in their place while Whisparr Sync cannot work.
 *
 * Drawn as Cove draws its own Home sections: a heading row with a quiet link on the right, and the
 * content under it with no card around it.
 */
import { useId, type ReactNode } from "react";
import { useQuery, type UseQueryResult } from "@tanstack/react-query";
import { Button, HueText, StatusText } from "@cove-extensions/ui-shared";
import { navigateToUrl } from "@cove/runtime/components";

import {
  whisparrSyncGetActivityOptions,
  whisparrSyncGetSetupCheckOptions,
  type SetupCheckView,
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
import { widgetStateFor, type WidgetState } from "./widgetStateLogic";

// The look of the "View All" link in Cove's own Home section headers.
const HEADER_LINK_CLASS =
  "inline-flex min-h-9 shrink-0 items-center whitespace-nowrap rounded-md px-2 text-sm text-muted hover:text-accent sm:min-h-0 sm:px-0 sm:text-xs";

const PENDING = <span className="text-muted">{WIDGET_VALUE_PENDING}</span>;
const NOT_READ = <HueText hue="amber">{WIDGET_NOT_READ}</HueText>;

// A notice about the setup carries its own way there.
const HEADER_LINKS_TO_SETTINGS: Record<WidgetState["kind"], boolean> = {
  checking: true,
  unread: true,
  ready: true,
  unreachable: true,
  refused: false,
  notConnected: false,
  setupNotFinished: false,
};

export function WhisparrDashboardWidget() {
  const headingId = useId();
  const setupReason = useSetupReadiness(widgetCheckFailed);
  const setup = useQuery({
    ...whisparrSyncGetSetupCheckOptions(),
    retry: retryUnlessRefused,
  }).data;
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
  const state = widgetStateFor(setupReason, setup);

  return (
    <section aria-labelledby={headingId}>
      {/* Cove's Home section header insets its row by `px-1`. */}
      <div className="mb-2 flex flex-wrap items-center justify-between gap-x-3 px-1">
        <h2 id={headingId} className="min-w-0 truncate text-base font-semibold text-foreground">
          {WIDGET_TITLE}
        </h2>
        {canOpenSettings && HEADER_LINKS_TO_SETTINGS[state.kind] && (
          <InAppLink href={SETTINGS_HREF} className={HEADER_LINK_CLASS}>
            {WIDGET_OPEN_SETTINGS}
          </InAppLink>
        )}
      </div>
      <div className="space-y-2 px-1">
        <WidgetBody
          state={state}
          activity={activity}
          renaming={setup?.renaming ?? null}
          canOpenSettings={canOpenSettings}
        />
      </div>
    </section>
  );
}

function WidgetBody({
  state,
  activity,
  renaming,
  canOpenSettings,
}: Readonly<{
  state: WidgetState;
  activity: UseQueryResult<WhisparrActivityView, unknown>;
  renaming: SetupCheckView["renaming"] | null;
  canOpenSettings: boolean;
}>) {
  const setupAgain = useSetupReadAgain();
  const now = useNow();

  switch (state.kind) {
    case "refused":
      return <p className="text-sm text-secondary">{state.reason}</p>;
    case "unreachable":
      return (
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
    case "notConnected":
      return (
        <WidgetNotice text={{ title: WIDGET_NOT_CONNECTED, body: null }}>
          {canOpenSettings && <OpenSettings />}
        </WidgetNotice>
      );
    case "setupNotFinished":
      return (
        <WidgetNotice text={{ title: WIDGET_SETUP_NOT_FINISHED, body: state.reason }}>
          {canOpenSettings && <OpenSettings />}
        </WidgetNotice>
      );
    // Values drawn before the setup answers could be replaced by a notice a moment later.
    case "checking":
      return <Values queue={PENDING} lastImport={PENDING} />;
    case "unread":
      return <Values setup={NOT_READ} {...valuesOf(activity, now)} />;
    case "ready":
      return (
        <>
          <Values {...valuesOf(activity, now)} />
          {renamingNotice(renaming) === "renamerNames" && (
            <p>
              <StatusText kind="muted">{WIDGET_RENAMING_TURNED_OFF}</StatusText>
            </p>
          )}
        </>
      );
  }
}

function valuesOf(
  { data: view, isError }: UseQueryResult<WhisparrActivityView, unknown>,
  now: number,
): { queue: ReactNode; lastImport: ReactNode } {
  if (view === undefined) {
    const value = isError ? NOT_READ : PENDING;
    return { queue: value, lastImport: value };
  }
  return {
    queue: view.queueCount === null ? NOT_READ : widgetQueueValue(view.queueCount),
    lastImport:
      view.lastImportAtUtc === null
        ? WIDGET_NO_IMPORT
        : (describeInstant(view.lastImportAtUtc, now) ?? view.lastImportAtUtc),
  };
}

function OpenSettings() {
  return (
    <Button
      onClick={() => {
        void navigateToUrl(SETTINGS_HREF);
      }}
    >
      {WIDGET_OPEN_SETTINGS}
    </Button>
  );
}

function Values({
  setup = null,
  queue,
  lastImport,
}: Readonly<{ setup?: ReactNode; queue: ReactNode; lastImport: ReactNode }>) {
  return (
    <dl className="flex flex-wrap gap-x-6 gap-y-1">
      {setup !== null && <Value label={WIDGET_SETUP}>{setup}</Value>}
      <Value label={WIDGET_QUEUE}>{queue}</Value>
      <Value label={WIDGET_LAST_IMPORT}>{lastImport}</Value>
    </dl>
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
