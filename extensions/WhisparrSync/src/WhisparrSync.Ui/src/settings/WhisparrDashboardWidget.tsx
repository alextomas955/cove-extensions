/**
 * Drawn as Cove draws its own Home sections: a heading row with a quiet link on the right, and no
 * card around the content.
 */
import { useId, type ReactNode } from "react";
import { useQuery, type UseQueryResult } from "@tanstack/react-query";
import { ExternalLink } from "lucide-react";
import { Button, HueText, StatusText } from "@cove-extensions/ui-shared";
import { navigateToUrl } from "@cove/runtime/components";

import {
  whisparrSyncCountWaitingOptions,
  whisparrSyncGetActivityOptions,
  type SetupCheckView,
  type WhisparrActivityView,
  type WhisparrPageLinks,
} from "../wire";
import type { SetupState } from "../common/lib/setupState";
import { useAccess } from "../common/lib/useAccess";
import { useReconnectPoll } from "../common/lib/useReconnectPoll";
import { useSetup, useSetupReadAgain } from "../common/lib/useSetup";
import { DisabledControl } from "../common/ui/DisabledControl";
import { Notice, noticeTextOf, type NoticeText } from "../common/ui/Notice";
import { InAppLink } from "../common/ui/PlaceSentence";
import { reach } from "../common/ui/reach";
import {
  counted,
  OPEN_IN_WHISPARR,
  SETTINGS_HREF,
  TRY_AGAIN,
  WAITING_FOR_WHISPARR,
  WAITING_HREF,
} from "../common/ui/copy";
import { QUESTIONED_LINKS_HREF, useQuestionedLinkCount } from "./useQuestionedLinkCount";
import { describeInstant } from "./relativeTime";
import { renamingNotice } from "./renaming/renaming";
import { useNow } from "../common/lib/useNow";
import { somethingWaits } from "./waiting/amount";
import { WAITING_TITLE, whatIsWaiting } from "./waiting/waitingCopy";
import {
  LINK_IN_QUESTION,
  openPageInWhisparr,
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
  WIDGET_WHISPARR_PAGES,
  widgetCheckFailed,
  widgetQueueValue,
} from "./settingsCopy";

// The look of the "View All" link in Cove's own Home section headers.
const HEADER_LINK_CLASS =
  "inline-flex min-h-11 shrink-0 items-center whitespace-nowrap rounded-md px-2 text-sm text-muted hover:text-accent sm:min-h-0 sm:px-0 sm:text-xs";

const PENDING = <span className="text-muted">{WIDGET_VALUE_PENDING}</span>;
const NOT_READ = <HueText hue="amber">{WIDGET_NOT_READ}</HueText>;

// A notice about the setup carries its own way there. An account that may not read the setup is
// offered none.
function headerLinksToSettings(setup: SetupState): boolean {
  return setup.kind === "failed" ? setup.reason === "unreachable" : setup.kind !== "notPermitted";
}

export function WhisparrDashboardWidget() {
  const headingId = useId();
  const { state: setup, query } = useSetup();
  // An unread queue is shown only once every setup check passes, so only then is it read again.
  const reconnectPoll = useReconnectPoll<WhisparrActivityView>(
    (state) =>
      setup.kind === "ready" && (state.status === "error" || state.data?.queueCount === null),
  );
  const activity = useQuery({
    ...whisparrSyncGetActivityOptions(),
    refetchInterval: reconnectPoll,
  });
  const { canConfigure, canOpenSettings } = useAccess();

  return (
    <section aria-labelledby={headingId}>
      {/* Cove's Home section header insets its row by `px-1`. */}
      <div className="mb-2 flex flex-wrap items-center justify-between gap-x-3 px-1">
        <h2 id={headingId} className="min-w-0 truncate text-base font-semibold text-foreground">
          {WIDGET_TITLE}
        </h2>
        {canOpenSettings && headerLinksToSettings(setup) && (
          <InAppLink href={SETTINGS_HREF} className={HEADER_LINK_CLASS}>
            {WIDGET_OPEN_SETTINGS}
          </InAppLink>
        )}
      </div>
      <div className="flex flex-col gap-3 px-1 sm:gap-2">
        <WidgetBody
          setup={setup}
          activity={activity}
          renaming={query.data?.renaming ?? null}
          canOpenSettings={canOpenSettings}
          canReview={canOpenSettings && canConfigure}
        />
      </div>
    </section>
  );
}

function WidgetBody({
  setup,
  activity,
  renaming,
  canOpenSettings,
  canReview,
}: Readonly<{
  setup: SetupState;
  activity: UseQueryResult<WhisparrActivityView, unknown>;
  renaming: SetupCheckView["renaming"] | null;
  canOpenSettings: boolean;
  /** Whether the account can open the page of what waits for the user. */
  canReview: boolean;
}>) {
  const setupAgain = useSetupReadAgain();
  const now = useNow();

  switch (setup.kind) {
    case "notPermitted":
      return <p className="text-sm text-secondary">{setup.sentence}</p>;
    case "failed":
      return setup.reason === "unreachable" ? (
        <WidgetNotice text={noticeTextOf(setup.sentence)}>
          <DisabledControl
            name={TRY_AGAIN}
            variant="ghost"
            reason={setupAgain.pending ? WAITING_FOR_WHISPARR : null}
            busy={setupAgain.pending}
            onClick={() =>
              setupAgain.readAgain(() => {
                void activity.refetch();
              })
            }
          />
        </WidgetNotice>
      ) : (
        <WidgetNotice text={setupNoticeText(setup)}>
          {canOpenSettings && <OpenSettings />}
        </WidgetNotice>
      );
    // Values drawn before the setup answers could be replaced by a notice a moment later.
    case "checking":
      return <Values queue={PENDING} lastImport={PENDING} />;
    case "unread":
      return (
        <>
          <WaitingThings canReview={canReview} />
          <QuestionedLinks />
          <Values setup={NOT_READ} {...valuesOf(activity, now)} />
          <WhisparrPages pages={activity.data?.pages ?? null} />
        </>
      );
    case "ready":
      return (
        <>
          <WaitingThings canReview={canReview} />
          <QuestionedLinks />
          <Values {...valuesOf(activity, now)} />
          <WhisparrPages pages={activity.data?.pages ?? null} />
          {renamingNotice(renaming) === "renamerNames" && (
            <p>
              <StatusText kind="muted">{WIDGET_RENAMING_TURNED_OFF}</StatusText>
            </p>
          )}
        </>
      );
  }
}

function setupNoticeText(setup: Extract<SetupState, { kind: "failed" }>): NoticeText {
  switch (setup.reason) {
    case "notConfigured":
      return { title: WIDGET_NOT_CONNECTED, body: null };
    case "versionTooOld":
      return noticeTextOf(setup.sentence);
    default:
      return { title: WIDGET_SETUP_NOT_FINISHED, body: widgetCheckFailed(setup.check) };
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
      view.lastImportAtUtc === null ? WIDGET_NO_IMPORT : describeInstant(view.lastImportAtUtc, now),
  };
}

function WhisparrPages({ pages }: Readonly<{ pages: WhisparrPageLinks | null }>) {
  if (pages === null) return null;
  return (
    <p className="flex flex-wrap items-center gap-x-4 gap-y-1 text-sm">
      <span className="basis-full text-secondary sm:basis-auto">{OPEN_IN_WHISPARR}</span>
      {(["queue", "wanted", "calendar"] as const).map((page) => (
        <a
          key={page}
          href={pages[page]}
          target="_blank"
          rel="noreferrer"
          aria-label={openPageInWhisparr(WIDGET_WHISPARR_PAGES[page])}
          className="inline-flex items-center gap-1 text-accent hover:underline"
          style={reach(12)}
        >
          {WIDGET_WHISPARR_PAGES[page]}
          <ExternalLink className="h-3.5 w-3.5" aria-hidden="true" />
        </a>
      ))}
    </p>
  );
}

function WaitingThings({ canReview }: Readonly<{ canReview: boolean }>) {
  const { data } = useQuery(whisparrSyncCountWaitingOptions());
  return data === undefined || !somethingWaits(data) ? null : (
    <WaitingLine
      label={WAITING_TITLE}
      value={whatIsWaiting(data)}
      href={canReview ? WAITING_HREF : null}
    />
  );
}

function QuestionedLinks() {
  const count = useQuestionedLinkCount();
  return count === 0 ? null : (
    <WaitingLine
      label={LINK_IN_QUESTION}
      value={counted(count, "video")}
      href={QUESTIONED_LINKS_HREF}
    />
  );
}

function WaitingLine({
  label,
  value,
  href,
}: Readonly<{
  label: string;
  value: string;
  /** Null for an account that cannot open the list. */
  href: string | null;
}>) {
  return (
    <p className="flex flex-wrap items-center gap-x-2 gap-y-1 text-sm">
      {/* The link's own name has it, so a screen reader does not read it twice. */}
      <span
        className="basis-full text-secondary sm:basis-auto"
        aria-hidden={href === null ? undefined : "true"}
      >
        {label}
      </span>
      {href === null ? (
        <span className="text-foreground">{value}</span>
      ) : (
        <InAppLink href={href} className="text-accent hover:underline" style={reach(12)}>
          <span className="sr-only">{label}:</span> {value}
        </InAppLink>
      )}
    </p>
  );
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
    <Notice tone="problem" text={text} heading="h3">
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
