/**
 * The dashboard widget: whether Whisparr Sync is set up, what Whisparr's queue holds, and when the
 * last import arrived, with the way to the settings page where each is acted on.
 */
import { useQuery } from "@tanstack/react-query";
import { Button, SectionCard, StatusText } from "@cove-extensions/ui-shared";

import { whisparrSyncGetActivityOptions, type WhisparrActivityView } from "../wire";
import { useReconnectPoll } from "../common/lib/useReconnectPoll";
import { useSetupReadiness } from "../common/lib/useSetupReadiness";
import { SettingsPathSentence } from "../common/ui/SettingsPathSentence";
import { describeInstant } from "./relativeTimeLogic";
import { useNow } from "./useNow";
import {
  WIDGET_NO_IMPORT_YET,
  WIDGET_OPEN_SETTINGS,
  WIDGET_QUEUE_UNREADABLE,
  WIDGET_SET_UP,
  WIDGET_TITLE,
  widgetLastImportSentence,
  widgetQueueSentence,
} from "./settingsCopy";

// The host resolves a settings tab from the `tab` query parameter, which it writes from
// `detailTab`. The value is the settings tab key the manifest registers.
const SETTINGS_ROUTE = { page: "settings", detailTab: "whisparr-sync" };

export function WhisparrDashboardWidget({
  onNavigate,
}: Readonly<{ onNavigate: (route: typeof SETTINGS_ROUTE) => void }>) {
  const setupReason = useSetupReadiness();
  // An unread queue is shown only once every setup check passes, so only then is it read again.
  const reconnectPoll = useReconnectPoll<WhisparrActivityView>(
    (state) =>
      setupReason === null && (state.status === "error" || state.data?.queueCount === null),
  );
  const activity = useQuery({
    ...whisparrSyncGetActivityOptions(),
    refetchInterval: reconnectPoll,
  });
  const now = useNow();
  const view = activity.data;

  let queue: string | null = null;
  let lastImport: string | null = null;
  if (view !== undefined) {
    // An unread queue while the setup is incomplete adds nothing to the setup sentence above it.
    if (view.queueCount !== null) queue = widgetQueueSentence(view.queueCount);
    else if (setupReason === null) queue = WIDGET_QUEUE_UNREADABLE;

    lastImport =
      view.lastImportAtUtc === null
        ? WIDGET_NO_IMPORT_YET
        : widgetLastImportSentence(
            describeInstant(view.lastImportAtUtc, now) ?? view.lastImportAtUtc,
          );
  } else if (activity.isError && setupReason === null) {
    queue = WIDGET_QUEUE_UNREADABLE;
  }

  return (
    <SectionCard title={WIDGET_TITLE}>
      <ul className="mb-4 list-none space-y-2 text-sm text-foreground">
        <li>
          {setupReason === null ? (
            <StatusText kind="success">{WIDGET_SET_UP}</StatusText>
          ) : (
            <StatusText kind="warning">
              <SettingsPathSentence sentence={setupReason} />
            </StatusText>
          )}
        </li>
        {queue === null ? null : <li>{queue}</li>}
        {lastImport === null ? null : <li>{lastImport}</li>}
      </ul>
      <Button
        variant="ghost"
        onClick={() => {
          onNavigate(SETTINGS_ROUTE);
        }}
      >
        {WIDGET_OPEN_SETTINGS}
      </Button>
    </SectionCard>
  );
}
