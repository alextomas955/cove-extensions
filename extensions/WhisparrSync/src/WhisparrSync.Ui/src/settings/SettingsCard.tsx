/**
 * The choices a person makes, each a row with its name at the left and its control at the right.
 *
 * Neither replacement choice moves, renames or deletes a file on disk, so both sentences say what
 * is kept. No performer choice monitors a performer, so the group says that nothing is downloaded.
 */
import { useId, type ReactNode } from "react";
import {
  HELPER_CLASS,
  SectionCard,
  Select,
  SUBTITLE_CLASS,
  Toggle,
} from "@cove-extensions/ui-shared";

import type { PerformersInWhisparr, UpgradeBehavior } from "../wire";
import { MarkedLine } from "../common/ui/MarkedLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import {
  PERFORMERS_HELPER,
  PERFORMERS_IN_EVERY_SCENE,
  PERFORMERS_IN_EVERY_SCENE_CONSEQUENCE,
  PERFORMERS_IN_SCENES_YOU_HAVE,
  PERFORMERS_IN_SCENES_YOU_HAVE_CONSEQUENCE,
  PERFORMERS_LEFT_HIDDEN,
  PERFORMERS_LEFT_HIDDEN_CONSEQUENCE,
  PERFORMERS_TITLE,
  QUALITY_PROFILE_HELPER,
  QUALITY_PROFILE_TITLE,
  ROOT_FOLDER_HELPER,
  ROOT_FOLDER_TITLE,
  SETTINGS_TITLE,
  SYNC_LINK_AFTER_SCAN,
  SYNC_LINK_AFTER_SCAN_HELPER,
  UPGRADE_DROPS_THE_SUPERSEDED_FILE,
  UPGRADE_KEEP_BOTH,
  UPGRADE_KEEP_ONLY_THE_NEW_FILE,
  UPGRADE_KEEPS_BOTH_FILES,
  UPGRADE_TITLE,
} from "./settingsCopy";
import type { AddChoiceControl, UseAddChoices } from "./useAddChoices";

export interface SettingsCardProps {
  addChoices: UseAddChoices;
  /** Where a browser opens Whisparr, for the sentences that name a page of it. */
  whisparrBase: string;
  behavior: UpgradeBehavior;
  onBehaviorChange: (next: UpgradeBehavior) => void;
  linkAfterScan: boolean;
  onLinkAfterScan: (checked: boolean) => void;
  performers: PerformersInWhisparr;
  onPerformersChange: (next: PerformersInWhisparr) => void;
}

interface Choice<T extends string> {
  readonly value: T;
  readonly label: string;
  readonly consequence?: string;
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
    label: PERFORMERS_IN_SCENES_YOU_HAVE,
    consequence: PERFORMERS_IN_SCENES_YOU_HAVE_CONSEQUENCE,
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

const ROW_CLASS = "border-t border-border pt-4";

export function SettingsCard({
  addChoices,
  whisparrBase,
  behavior,
  onBehaviorChange,
  linkAfterScan,
  onLinkAfterScan,
  performers,
  onPerformersChange,
}: Readonly<SettingsCardProps>) {
  const linkHelpId = useId();
  return (
    <SectionCard title={SETTINGS_TITLE}>
      <AddChoiceRow
        title={QUALITY_PROFILE_TITLE}
        help={QUALITY_PROFILE_HELPER}
        control={addChoices.qualityProfile}
        whisparrBase={whisparrBase}
      />
      {addChoices.rootFolder === null ? null : (
        <AddChoiceRow
          title={ROOT_FOLDER_TITLE}
          help={ROOT_FOLDER_HELPER}
          control={addChoices.rootFolder}
          whisparrBase={whisparrBase}
        />
      )}
      <ChoiceRow
        title={UPGRADE_TITLE}
        choices={UPGRADE_CHOICES}
        value={behavior}
        onChange={onBehaviorChange}
      />
      {/* On a narrow page the switch shares the line of the name, with the help below both. */}
      <div className={`${ROW_CLASS} grid grid-cols-3 gap-x-6 gap-y-1`}>
        <div className="contents sm:block">
          <h4 className={`col-span-2 ${SUBTITLE_CLASS}`}>{SYNC_LINK_AFTER_SCAN}</h4>
        </div>
        <div className="contents items-center gap-3 sm:col-span-2 sm:flex">
          <div style={{ justifySelf: "end" }}>
            <Toggle
              label=""
              ariaLabel={SYNC_LINK_AFTER_SCAN}
              describedBy={linkHelpId}
              checked={linkAfterScan}
              onChange={onLinkAfterScan}
            />
          </div>
          <p id={linkHelpId} className={`col-span-3 min-w-0 ${HELPER_CLASS}`}>
            {SYNC_LINK_AFTER_SCAN_HELPER}
          </p>
        </div>
      </div>
      <ChoiceRow
        title={PERFORMERS_TITLE}
        help={PERFORMERS_HELPER}
        choices={PERFORMER_CHOICES}
        value={performers}
        onChange={onPerformersChange}
      />
    </SectionCard>
  );
}

// The host stylesheet has no class for a width between its named ones.
const SELECT_MAX_WIDTH_PX = 420;

function AddChoiceRow({
  title,
  help,
  control: { field, choose },
  whisparrBase,
}: Readonly<{
  title: string;
  help: string;
  control: AddChoiceControl;
  whisparrBase: string;
}>) {
  const id = useId();
  const { problem, note } = field;
  const says = problem !== null || note !== null;
  return (
    <div className={`${ROW_CLASS} grid grid-cols-1 gap-x-6 gap-y-3 sm:grid-cols-3`}>
      {/* From the sm width on, the name stands level with the text in the select. */}
      <div className="sm:py-2 sm:pb-0">
        <h4 className={SUBTITLE_CLASS}>
          <label htmlFor={id}>{title}</label>
        </h4>
        <p id={`${id}-help`} className={`mt-1 ${HELPER_CLASS}`}>
          {help}
        </p>
      </div>
      <div className="min-w-0 space-y-2 sm:col-span-2">
        <div style={{ maxWidth: SELECT_MAX_WIDTH_PX }}>
          <Select
            id={id}
            describedBy={says ? `${id}-help ${id}-state` : `${id}-help`}
            value={field.value}
            options={field.options}
            disabled={field.disabled}
            onChange={choose}
          />
        </div>
        {says && (
          <div id={`${id}-state`} className="space-y-2">
            {problem === null ? null : <MarkedLine mark="problem" size="sm" sentence={problem} />}
            {note === null ? null : (
              <p className={HELPER_CLASS}>
                <PlaceSentence sentence={note} whisparrBase={whisparrBase} />
              </p>
            )}
          </div>
        )}
      </div>
    </div>
  );
}

function ChoiceRow<T extends string>({
  title,
  help,
  choices,
  value,
  onChange,
}: Readonly<{
  title: string;
  help?: string;
  choices: readonly Choice<T>[];
  value: T;
  onChange: (next: T) => void;
}>): ReactNode {
  const name = useId();

  return (
    <div className={`${ROW_CLASS} grid grid-cols-1 gap-x-6 gap-y-3 sm:grid-cols-3`}>
      <div>
        <h4 id={`${name}-title`} className={SUBTITLE_CLASS}>
          {title}
        </h4>
        {help === undefined ? null : (
          <p id={`${name}-help`} className={`mt-1 ${HELPER_CLASS}`}>
            {help}
          </p>
        )}
      </div>
      <div
        role="radiogroup"
        aria-labelledby={`${name}-title`}
        aria-describedby={help === undefined ? undefined : `${name}-help`}
        className="min-w-0 space-y-3 sm:col-span-2"
      >
        {choices.map(({ value: choice, label, consequence }) => {
          const id = `${name}-${choice}`;
          return (
            <div key={choice} className="flex items-start gap-2">
              <input
                type="radio"
                id={id}
                name={name}
                checked={value === choice}
                aria-describedby={consequence === undefined ? undefined : `${id}-consequence`}
                onChange={() => {
                  onChange(choice);
                }}
                className="mt-1 accent-accent"
              />
              <div className="min-w-0">
                <label htmlFor={id} className="text-sm text-foreground">
                  {label}
                </label>
                {consequence === undefined ? null : (
                  <p id={`${id}-consequence`} className={HELPER_CLASS}>
                    {consequence}
                  </p>
                )}
              </div>
            </div>
          );
        })}
      </div>
    </div>
  );
}
