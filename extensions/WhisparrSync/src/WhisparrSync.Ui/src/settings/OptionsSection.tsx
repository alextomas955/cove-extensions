/**
 * Every stored setting the status card does not hold, each in a row that opens. A row whose
 * controls are in the status card, or that cannot act, is left out. Closing a row loses no edit,
 * because each draft lives in the hook that owns it.
 *
 * Neither replacement choice moves, renames or deletes a file on disk, so both consequence
 * sentences say so. No performer choice monitors a performer, so the group ends on that fact.
 */
import { useId, type ReactNode } from "react";
import {
  CollapsibleSection,
  HELPER_CLASS,
  LABEL_CLASS,
  SectionCard,
  Toggle,
} from "@cove-extensions/ui-shared";

import type { PerformersInWhisparr, UpgradeBehavior } from "../wire";
import {
  CONNECT_TITLE,
  importsAndScansSummary,
  IMPORTS_AND_SCANS_TITLE,
  OPTIONS_TITLE,
  PERFORMERS_IN_EVERY_SCENE,
  PERFORMERS_IN_EVERY_SCENE_CONSEQUENCE,
  PERFORMERS_IN_SCENES_YOU_OWN,
  PERFORMERS_IN_SCENES_YOU_OWN_CONSEQUENCE,
  PERFORMERS_LEFT_HIDDEN,
  PERFORMERS_LEFT_HIDDEN_CONSEQUENCE,
  PERFORMERS_NOT_MONITORED,
  PERFORMERS_TITLE,
  SYNC_LINK_AFTER_SCAN,
  SYNC_LINK_AFTER_SCAN_HELPER,
  UPGRADE_DROPS_THE_SUPERSEDED_FILE,
  UPGRADE_KEEP_BOTH,
  UPGRADE_KEEP_ONLY_THE_NEW_FILE,
  UPGRADE_KEEPS_BOTH_FILES,
  UPGRADE_TITLE,
  WEBHOOK_SECTION_TITLE,
} from "./settingsCopy";

export interface OptionsSectionProps {
  /** The stored address, which the closed connection row shows. */
  connectionAddress: string;
  /** The connection's fields and test, or null while the first setup step holds them. */
  connectionControls: ReactNode;
  /** The address Whisparr is given for Cove, which the closed webhook row shows. */
  webhookAddress: string;
  /** The webhook form, or null while the status card draws it. */
  webhookForm: ReactNode;
  /** The folder row, or null while Whisparr cannot be asked about folders. */
  folders: ReactNode;
  /** The stored choices, which the closed imports row shows. */
  storedBehavior: UpgradeBehavior;
  storedLinkAfterScan: boolean;
  behavior: UpgradeBehavior;
  onBehaviorChange: (next: UpgradeBehavior) => void;
  linkAfterScan: boolean;
  onLinkAfterScan: (checked: boolean) => void;
  storedPerformers: PerformersInWhisparr;
  performers: PerformersInWhisparr;
  onPerformersChange: (next: PerformersInWhisparr) => void;
}

interface Choice<T extends string> {
  readonly value: T;
  readonly label: string;
  readonly consequence: string;
}

const UPGRADE_CHOICES: readonly Choice<UpgradeBehavior>[] = [
  { value: "add", label: UPGRADE_KEEP_BOTH, consequence: UPGRADE_KEEPS_BOTH_FILES },
  {
    value: "replace",
    label: UPGRADE_KEEP_ONLY_THE_NEW_FILE,
    consequence: UPGRADE_DROPS_THE_SUPERSEDED_FILE,
  },
];

const PERFORMER_CHOICES: readonly Choice<PerformersInWhisparr>[] = [
  {
    value: "inScenesYouOwn",
    label: PERFORMERS_IN_SCENES_YOU_OWN,
    consequence: PERFORMERS_IN_SCENES_YOU_OWN_CONSEQUENCE,
  },
  {
    value: "inEveryScene",
    label: PERFORMERS_IN_EVERY_SCENE,
    consequence: PERFORMERS_IN_EVERY_SCENE_CONSEQUENCE,
  },
  {
    value: "hiddenByWhisparr",
    label: PERFORMERS_LEFT_HIDDEN,
    consequence: PERFORMERS_LEFT_HIDDEN_CONSEQUENCE,
  },
];

export function OptionsSection({
  connectionAddress,
  connectionControls,
  webhookAddress,
  webhookForm,
  folders,
  storedBehavior,
  storedLinkAfterScan,
  behavior,
  onBehaviorChange,
  linkAfterScan,
  onLinkAfterScan,
  storedPerformers,
  performers,
  onPerformersChange,
}: Readonly<OptionsSectionProps>) {
  return (
    <SectionCard title={OPTIONS_TITLE}>
      <div className="space-y-2">
        {connectionControls === null ? null : (
          <CollapsibleSection title={CONNECT_TITLE} summary={connectionAddress}>
            {connectionControls}
          </CollapsibleSection>
        )}
        {webhookForm === null ? null : (
          <CollapsibleSection title={WEBHOOK_SECTION_TITLE} summary={webhookAddress}>
            {webhookForm}
          </CollapsibleSection>
        )}
        <CollapsibleSection
          title={IMPORTS_AND_SCANS_TITLE}
          summary={importsAndScansSummary(storedBehavior, storedLinkAfterScan, storedPerformers)}
        >
          <Choices
            title={UPGRADE_TITLE}
            choices={UPGRADE_CHOICES}
            value={behavior}
            onChange={onBehaviorChange}
          />
          <div className="border-t border-border pt-4">
            <Toggle
              label={SYNC_LINK_AFTER_SCAN}
              helper={SYNC_LINK_AFTER_SCAN_HELPER}
              checked={linkAfterScan}
              onChange={onLinkAfterScan}
            />
          </div>
          <div className="border-t border-border pt-4">
            <Choices
              title={PERFORMERS_TITLE}
              choices={PERFORMER_CHOICES}
              value={performers}
              onChange={onPerformersChange}
            />
            <p className={`mt-3 ${HELPER_CLASS}`}>{PERFORMERS_NOT_MONITORED}</p>
          </div>
        </CollapsibleSection>
        {folders}
      </div>
    </SectionCard>
  );
}

function Choices<T extends string>({
  title,
  choices,
  value,
  onChange,
}: Readonly<{
  title: string;
  choices: readonly Choice<T>[];
  value: T;
  onChange: (next: T) => void;
}>) {
  const name = useId();

  // A field label, not a heading: the row title above it is the heading of this block.
  return (
    <div className="space-y-3">
      <p id={`${name}-title`} className={`mb-1 block ${LABEL_CLASS}`}>
        {title}
      </p>
      <div role="radiogroup" aria-labelledby={`${name}-title`} className="space-y-3">
        {choices.map((choice) => {
          const id = `${name}-${choice.value}`;
          return (
            <div key={choice.value} className="flex items-start gap-2">
              <input
                type="radio"
                id={id}
                name={name}
                checked={value === choice.value}
                aria-describedby={`${id}-consequence`}
                onChange={() => {
                  onChange(choice.value);
                }}
                className="mt-1 accent-accent"
              />
              <div>
                <label htmlFor={id} className="text-sm text-secondary">
                  {choice.label}
                </label>
                <p id={`${id}-consequence`} className={`mt-1 ${HELPER_CLASS}`}>
                  {choice.consequence}
                </p>
              </div>
            </div>
          );
        })}
      </div>
    </div>
  );
}
