/**
 * What Whisparr's imports do in Cove: whether they arrive, and what a file that replaces another
 * does to the scene Cove already holds.
 *
 * Neither replacement choice moves, renames or deletes a file on disk, so both consequence
 * sentences say so.
 */
import { useId, type ReactNode } from "react";
import { CardSection, SectionCard, StatusText } from "@cove-extensions/ui-shared";

import type { CallbackView, UpgradeBehavior } from "../wire";
import { AsyncRegion } from "../common/ui/AsyncRegion";
import { deriveAsyncRegionState } from "../common/ui/asyncRegionLogic";
import { READ_IS_STALE } from "../common/ui/copy";
import {
  IMPORTS_DESCRIPTION,
  IMPORTS_TITLE,
  LESS_PRIVATE_FORM_NOTE,
  UPGRADE_DROPS_THE_SUPERSEDED_FILE,
  UPGRADE_KEEP_BOTH,
  UPGRADE_KEEP_ONLY_THE_NEW_FILE,
  UPGRADE_KEEPS_BOTH_FILES,
  UPGRADE_TITLE,
  WEBHOOK_DETAILS,
  WEBHOOK_READING_THE_STATUS,
  WEBHOOK_STATUS_NOT_READ,
} from "./settingsCopy";
import {
  describeRegistration,
  registrationRead,
  shouldShowLessPrivateFormNote,
} from "./registrationLogic";

export interface ImportsSectionProps {
  view: CallbackView | null;
  readFailed: boolean;
  /** The instant the last import's age is measured from. */
  now: number;
  /** The webhook form, or null while the status card draws it. */
  webhookForm: ReactNode;
  behavior: UpgradeBehavior;
  onBehaviorChange: (next: UpgradeBehavior) => void;
}

const CHOICES: readonly { value: UpgradeBehavior; label: string; consequence: string }[] = [
  { value: "add", label: UPGRADE_KEEP_BOTH, consequence: UPGRADE_KEEPS_BOTH_FILES },
  {
    value: "replace",
    label: UPGRADE_KEEP_ONLY_THE_NEW_FILE,
    consequence: UPGRADE_DROPS_THE_SUPERSEDED_FILE,
  },
];

export function ImportsSection({
  view,
  readFailed,
  now,
  webhookForm,
  behavior,
  onBehaviorChange,
}: Readonly<ImportsSectionProps>) {
  return (
    <SectionCard title={IMPORTS_TITLE} description={IMPORTS_DESCRIPTION}>
      <AsyncRegion
        state={deriveAsyncRegionState(registrationRead(view, readFailed))}
        reading={<StatusText kind="muted">{WEBHOOK_READING_THE_STATUS}</StatusText>}
        outageNotice={<StatusText kind="error">{READ_IS_STALE}</StatusText>}
        content={<Status view={view} now={now} />}
        empty={<Status view={view} now={now} />}
        failed={<StatusText kind="error">{WEBHOOK_STATUS_NOT_READ}</StatusText>}
      />
      {webhookForm === null ? null : (
        <details>
          <summary className="cursor-pointer text-sm text-accent">{WEBHOOK_DETAILS}</summary>
          <div className="mt-3 rounded-xl border border-border bg-card p-4">{webhookForm}</div>
        </details>
      )}

      <CardSection title={UPGRADE_TITLE} divided>
        <Choices behavior={behavior} onChange={onBehaviorChange} />
      </CardSection>
    </SectionCard>
  );
}

function Status({ view, now }: Readonly<{ view: CallbackView | null; now: number }>) {
  if (view === null) {
    return null;
  }

  const described = describeRegistration(view, now);

  return (
    <div className="space-y-1">
      <div>
        <StatusText kind={described.tone}>{described.sentence}</StatusText>
      </div>
      {shouldShowLessPrivateFormNote(view) ? (
        <div role="note">
          <StatusText kind="warning">{LESS_PRIVATE_FORM_NOTE}</StatusText>
        </div>
      ) : null}
    </div>
  );
}

function Choices({
  behavior,
  onChange,
}: Readonly<{ behavior: UpgradeBehavior; onChange: (next: UpgradeBehavior) => void }>) {
  const name = useId();

  return (
    <div role="radiogroup" aria-label={UPGRADE_TITLE} className="space-y-3">
      {CHOICES.map((choice) => {
        const id = `${name}-${choice.value}`;
        return (
          <div key={choice.value} className="flex items-start gap-2">
            <input
              type="radio"
              id={id}
              name={name}
              checked={behavior === choice.value}
              aria-describedby={`${id}-consequence`}
              onChange={() => {
                onChange(choice.value);
              }}
              className="mt-1 accent-accent"
            />
            <div>
              <label htmlFor={id} className="text-sm text-foreground">
                {choice.label}
              </label>
              <p id={`${id}-consequence`} className="mt-1 text-xs text-secondary">
                {choice.consequence}
              </p>
            </div>
          </div>
        );
      })}
    </div>
  );
}
