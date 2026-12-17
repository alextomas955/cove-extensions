/**
 * Whether Whisparr Sync is set up, and what to change where it is not. Cove changes nothing in
 * Whisparr while a check fails, so this card comes first.
 *
 * A check that failed or warns is listed with its repair. A check that passed sits behind a
 * disclosure.
 */
import type { ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { SectionCard, Spinner, StatusPill, StatusText } from "@cove-extensions/ui-shared";

import {
  whisparrSyncGetWhisparrHealthOptions,
  type SetupCheckItem,
  type WhisparrSyncSettingsView,
} from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { DisabledControl } from "../common/ui/DisabledControl";
import { StateGlyph } from "../common/ui/StateGlyph";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import {
  READ_IS_STALE,
  SETUP_CHECK_AGAIN,
  SETUP_CHECK_AGAIN_FAILED,
  SETUP_CHECK_NAME,
  SETUP_COULD_NOT_BE_READ,
  SETUP_IS_BEING_CHECKED,
  SETUP_NOTHING_CHANGES_YET,
  SETUP_READY,
  SETUP_STATE_LABEL,
  SETUP_TITLE,
  setupChecksFailedTitle,
  setupChecksNotRunSentence,
  setupPassedChecks,
} from "../common/ui/copy";
import {
  connectedInstanceSentence,
  HEALTH_NO_ISSUES,
  lastReachableSentence,
  OPEN_WHISPARR_SETTINGS,
} from "./settingsCopy";
import { describeInstant } from "./relativeTimeLogic";
import { sentenceFor, whisparrSettingsHref } from "./setupStatusLogic";
import type { UseSetupCheck } from "./useSetupCheck";

export interface SetupStatusSectionProps {
  setup: UseSetupCheck;
  settings: WhisparrSyncSettingsView;
  /** The instant the last test's age is measured from. */
  now: number;
  /** Drawn under the webhook check while that check asks for a registration, or null. */
  webhookForm: ReactNode;
  /** Drawn under the checks while a root folder check asks for a path, or null. */
  folderPrompts: ReactNode;
}

export function SetupStatusSection({
  setup,
  settings,
  now,
  webhookForm,
  folderPrompts,
}: Readonly<SetupStatusSectionProps>) {
  const health = useQuery(whisparrSyncGetWhisparrHealthOptions());
  const { view } = setup;
  const noHealthIssues = health.data?.outcome === "read" && health.data.messages.length === 0;
  const heading = headingFor(setup, settings, noHealthIssues);

  return (
    <SectionCard
      title={heading.title}
      description={heading.description}
      badge={
        view === null ? undefined : (
          <span className={view.ready ? "text-green-400" : "text-red-400"}>
            <StateGlyph iconKey={view.ready ? "check" : "circleAlert"} className="h-5 w-5" />
          </span>
        )
      }
      headerRight={
        <div className="flex items-center gap-3" aria-busy={setup.checking}>
          {setup.checking ? <Spinner /> : null}
          <DisabledControl
            name={SETUP_CHECK_AGAIN}
            variant="ghost"
            reason={setup.checking ? SETUP_IS_BEING_CHECKED : null}
            onClick={setup.checkAgain}
          />
        </div>
      }
    >
      <AsyncRegion
        state={deriveAsyncRegionState(setup.read)}
        reading={<StatusText kind="muted">{SETUP_IS_BEING_CHECKED}</StatusText>}
        outageNotice={<StatusText kind="error">{READ_IS_STALE}</StatusText>}
        content={
          <Checks
            items={view?.items ?? []}
            settings={settings}
            now={now}
            webhookForm={webhookForm}
            folderPrompts={folderPrompts}
          />
        }
        // Unreachable: every answer carries the checks. Given the failed node so that reaching it
        // states something.
        empty={<StatusText kind="error">{SETUP_COULD_NOT_BE_READ}</StatusText>}
        failed={<StatusText kind="error">{SETUP_COULD_NOT_BE_READ}</StatusText>}
      />
      {/* With no result on screen, the failed read's own sentence already says so. */}
      {setup.checkFailed && view !== null ? (
        <div>
          <StatusText kind="error">{SETUP_CHECK_AGAIN_FAILED}</StatusText>
        </div>
      ) : null}
    </SectionCard>
  );
}

function headingFor(
  { view }: UseSetupCheck,
  { connection }: WhisparrSyncSettingsView,
  noHealthIssues: boolean,
): { title: string; description?: string } {
  if (view === null) return { title: SETUP_TITLE };
  if (!view.ready) {
    return {
      title: setupChecksFailedTitle(view.items.filter((item) => item.state === "failed").length),
      description: SETUP_NOTHING_CHANGES_YET,
    };
  }
  const connected = connectedInstanceSentence(connection.recordedVersion, connection.address);
  return {
    title: SETUP_READY,
    description: noHealthIssues ? `${connected} ${HEALTH_NO_ISSUES}` : connected,
  };
}

function Checks({
  items,
  settings,
  now,
  webhookForm,
  folderPrompts,
}: Readonly<Omit<SetupStatusSectionProps, "setup"> & { items: readonly SetupCheckItem[] }>) {
  const outstanding = items.flatMap((item) =>
    item.state === "failed" || item.state === "warning" ? [{ item, state: item.state }] : [],
  );
  const passed = items.filter((item) => item.state === "passed");
  const notRun = items.filter((item) => item.state === "notRun").length;

  return (
    <>
      {outstanding.length === 0 ? null : (
        <ul className="list-none space-y-2">
          {outstanding.map(({ item, state }) => (
            <Outstanding key={keyOf(item)} item={item} state={state} settings={settings}>
              {item.kind === "connection" ? <LastReachable settings={settings} now={now} /> : null}
              {item.reason === "notRegistered" ? webhookForm : null}
            </Outstanding>
          ))}
        </ul>
      )}

      {folderPrompts}

      {notRun === 0 ? null : (
        <div>
          <StatusText kind="muted">{setupChecksNotRunSentence(notRun)}</StatusText>
        </div>
      )}

      {passed.length === 0 ? null : (
        <details>
          <summary className="cursor-pointer text-sm text-accent">
            {setupPassedChecks(passed.length)}
          </summary>
          <ul className="mt-3 grid list-none grid-cols-1 gap-2 md:grid-cols-2">
            {passed.map((item) => (
              <li key={keyOf(item)} className="flex min-w-0 items-center gap-2 text-sm">
                <span className="text-green-400">
                  <StateGlyph iconKey="check" />
                </span>
                <span className="text-foreground">{SETUP_CHECK_NAME[item.kind]}</span>
                <Subject item={item} />
              </li>
            ))}
          </ul>
        </details>
      )}
    </>
  );
}

// A check can hold one row per folder, so its kind alone does not key a row.
const keyOf = (item: SetupCheckItem) => `${item.kind}:${item.subject ?? ""}`;

function Outstanding({
  item,
  state,
  settings,
  children,
}: Readonly<{
  item: SetupCheckItem;
  state: keyof typeof SETUP_STATE_LABEL;
  settings: WhisparrSyncSettingsView;
  children: ReactNode;
}>) {
  const href = whisparrSettingsHref(item.reason, settings.webAddress, settings.connection.address);

  return (
    <li className="space-y-2 rounded-xl border border-border bg-card px-4 py-3">
      <div className="flex flex-wrap items-center gap-2">
        <StatusPill
          variant={state === "failed" ? "red" : "amber"}
          shape="tag"
          icon={<StateGlyph iconKey="circleAlert" />}
        >
          {SETUP_STATE_LABEL[state]}
        </StatusPill>
        <span className="text-sm font-semibold text-foreground">{SETUP_CHECK_NAME[item.kind]}</span>
        <Subject item={item} />
      </div>
      <p className="text-sm text-secondary">{sentenceFor(item)}</p>
      {href === null ? null : (
        <a
          href={href}
          target="_blank"
          rel="noreferrer"
          className="text-sm text-accent hover:underline"
        >
          {OPEN_WHISPARR_SETTINGS}
        </a>
      )}
      {children}
    </li>
  );
}

function LastReachable({
  settings,
  now,
}: Readonly<{ settings: WhisparrSyncSettingsView; now: number }>) {
  const { lastReachableAtUtc } = settings.connection;
  const when = lastReachableAtUtc === null ? null : describeInstant(lastReachableAtUtc, now);
  return when === null ? null : (
    <div>
      <StatusText kind="muted">{lastReachableSentence(when)}</StatusText>
    </div>
  );
}

function Subject({ item }: Readonly<{ item: SetupCheckItem }>) {
  return item.subject === null ? null : (
    <span className="min-w-0 break-all font-mono text-sm text-primary">{item.subject}</span>
  );
}
