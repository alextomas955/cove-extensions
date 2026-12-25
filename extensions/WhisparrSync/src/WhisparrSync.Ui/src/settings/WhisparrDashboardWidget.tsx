/**
 * The dashboard widget: whether Whisparr Sync is set up, what Whisparr's queue holds, and when the
 * last import arrived, with the way to the settings page where each is acted on.
 *
 * Drawn as Cove draws its own Home sections: a heading row with the control on the right, and the
 * rows under it with no card around them.
 */
import { useId, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { Button, HueText, LABEL_CLASS, StatusPill, StatusText } from "@cove-extensions/ui-shared";

import {
  whisparrSyncGetAccessOptions,
  whisparrSyncGetActivityOptions,
  whisparrSyncGetSetupCheckOptions,
  type WhisparrActivityView,
} from "../wire";
import { useReconnectPoll } from "../common/lib/useReconnectPoll";
import { useSetupReadiness } from "../common/lib/useSetupReadiness";
import { retryUnlessRefused } from "../common/lib/wireErrors";
import { StateGlyph } from "../common/ui/StateGlyph";
import {
  SETUP_COULD_NOT_BE_READ_ELSEWHERE,
  SETUP_IS_BEING_CHECKED,
  SETUP_NEEDS_VIDEOS_VIEW,
} from "../common/ui/copy";
import { describeInstant } from "./relativeTimeLogic";
import { renamingNotice } from "./renamingLogic";
import { useNow } from "./useNow";
import {
  WIDGET_LAST_IMPORT,
  WIDGET_NO_IMPORT,
  WIDGET_OPEN_SETTINGS,
  WIDGET_QUEUE,
  WIDGET_QUEUE_NOT_READ,
  WIDGET_RENAMING_TURNED_OFF,
  WIDGET_SETUP,
  WIDGET_SETUP_NOT_FINISHED,
  WIDGET_SETUP_READY,
  WIDGET_TITLE,
  WIDGET_VALUE_PENDING,
  widgetCheckFailed,
  widgetQueueValue,
} from "./settingsCopy";

// The host resolves a settings tab from the `tab` query parameter, which it writes from
// `detailTab`. The value is the settings tab key the manifest registers.
const SETTINGS_ROUTE = { page: "settings", detailTab: "whisparr-sync" };

const PENDING = <span className="text-muted">{WIDGET_VALUE_PENDING}</span>;
const NOT_READ = <HueText hue="amber">{WIDGET_QUEUE_NOT_READ}</HueText>;

export function WhisparrDashboardWidget({
  onNavigate,
}: Readonly<{ onNavigate: (route: typeof SETTINGS_ROUTE) => void }>) {
  const headingId = useId();
  const setupReason = useSetupReadiness(widgetCheckFailed);
  const renaming = useQuery({ ...whisparrSyncGetSetupCheckOptions(), retry: retryUnlessRefused })
    .data?.renaming;
  // An unread queue is shown only once every setup check passes, so only then is it read again.
  const reconnectPoll = useReconnectPoll<WhisparrActivityView>(
    (state) =>
      setupReason === null && (state.status === "error" || state.data?.queueCount === null),
  );
  const activity = useQuery({
    ...whisparrSyncGetActivityOptions(),
    refetchInterval: reconnectPoll,
  });
  // Cove shows the settings tab only to an account that may change Cove's own settings, and sends
  // any other account that opens its address to its own account page.
  const access = useQuery({ ...whisparrSyncGetAccessOptions(), retry: retryUnlessRefused });
  const canOpenSettings = access.data?.canOpenSettings === true;
  const now = useNow();
  const view = activity.data;

  const checking = setupReason === SETUP_IS_BEING_CHECKED;
  const refused = setupReason === SETUP_NEEDS_VIDEOS_VIEW;
  const unread = refused || setupReason === SETUP_COULD_NOT_BE_READ_ELSEWHERE;
  // An unread setup is not known to be unfinished.
  const notFinished = setupReason !== null && !checking && !unread;

  let setup: ReactNode = PENDING;
  if (setupReason === null) {
    setup = (
      <div className="space-y-1">
        <StatusPill variant="green" shape="tag" icon={<StateGlyph iconKey="check" />}>
          {WIDGET_SETUP_READY}
        </StatusPill>
        {renamingNotice(renaming ?? null) === "renamerNames" ? (
          <p>
            <StatusText kind="muted">{WIDGET_RENAMING_TURNED_OFF}</StatusText>
          </p>
        ) : null}
      </div>
    );
  } else if (unread) {
    setup = <span className="text-secondary">{refused ? setupReason : WIDGET_QUEUE_NOT_READ}</span>;
  } else if (notFinished) {
    setup = (
      <div className="space-y-1">
        <StatusPill variant="red" shape="tag" icon={<StateGlyph iconKey="ban" />}>
          {WIDGET_SETUP_NOT_FINISHED}
        </StatusPill>
        <p>
          <StatusText kind="error">{setupReason}</StatusText>
        </p>
      </div>
    );
  }

  let queue: ReactNode = PENDING;
  let lastImport: ReactNode = PENDING;
  if (view !== undefined) {
    queue = view.queueCount === null ? NOT_READ : widgetQueueValue(view.queueCount);
    lastImport =
      view.lastImportAtUtc === null
        ? WIDGET_NO_IMPORT
        : (describeInstant(view.lastImportAtUtc, now) ?? view.lastImportAtUtc);
  } else if (activity.isError) {
    queue = NOT_READ;
    lastImport = NOT_READ;
  }

  return (
    <section aria-labelledby={headingId}>
      {/* Cove's Home section header insets its row by `px-1`. */}
      <div className="mb-2 flex items-center justify-between gap-4 px-1">
        <h2 id={headingId} className="text-base font-semibold text-foreground">
          {WIDGET_TITLE}
        </h2>
        {canOpenSettings ? (
          <Button
            variant={notFinished ? "primary" : "ghost"}
            onClick={() => {
              onNavigate(SETTINGS_ROUTE);
            }}
          >
            {WIDGET_OPEN_SETTINGS}
          </Button>
        ) : null}
      </div>
      <dl className="space-y-2 px-1">
        <Row label={WIDGET_SETUP}>{setup}</Row>
        {/* Until the setup is finished the queue and the last import add nothing to the step. */}
        {notFinished ? null : (
          <>
            <Row label={WIDGET_QUEUE}>{queue}</Row>
            <Row label={WIDGET_LAST_IMPORT}>{lastImport}</Row>
          </>
        )}
      </dl>
    </section>
  );
}

function Row({ label, children }: Readonly<{ label: string; children: ReactNode }>) {
  return (
    <div className="flex items-baseline gap-3">
      <dt className={`w-28 shrink-0 ${LABEL_CLASS}`}>{label}</dt>
      <dd className="min-w-0 text-sm text-foreground">{children}</dd>
    </div>
  );
}
