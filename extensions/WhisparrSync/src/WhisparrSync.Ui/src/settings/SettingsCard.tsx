import { useId, type ReactNode } from "react";
import { HELPER_CLASS, SectionCard, Select, SUBTITLE_CLASS } from "@cove-extensions/ui-shared";

import type {
  DeletedFileBehavior,
  MetadataSource,
  NewVideoBehavior,
  PerformersInWhisparr,
  UpgradeBehavior,
} from "../wire";
import { MarkedLine } from "../common/ui/MarkedLine";
import { PlaceSentence } from "../common/ui/PlaceSentence";
import {
  DELETED_EXCLUDE,
  DELETED_EXCLUDE_CONSEQUENCE,
  DELETED_HELPER,
  DELETED_KEEP_MONITORED,
  DELETED_KEEP_MONITORED_CONSEQUENCE,
  DELETED_TITLE,
  DELETED_UNMONITOR,
  DELETED_UNMONITOR_CONSEQUENCE,
  NEW_VIDEO_ADD_AND_LINK,
  NEW_VIDEO_ADD_AND_LINK_CONSEQUENCE,
  NEW_VIDEO_DO_NOTHING,
  NEW_VIDEO_DO_NOTHING_CONSEQUENCE,
  NEW_VIDEO_LINK,
  NEW_VIDEO_LINK_CONSEQUENCE,
  NEW_VIDEO_TITLE,
  newVideoHelp,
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
  SETTINGS_TITLE,
  UPGRADE_HELPER,
  UPGRADE_KEEP_OTHERS,
  UPGRADE_KEEP_ONLY_THE_NEW_FILE,
  UPGRADE_OTHERS_LEAVE,
  UPGRADE_OTHERS_STAY,
  UPGRADE_TITLE,
} from "./settingsCopy";
import type { UseQualityProfile } from "./useQualityProfile";
import type { UseSettingsDraft } from "./useSettingsDraft";

export interface SettingsCardProps {
  qualityProfile: UseQualityProfile;
  whisparrBase: string;
  /** Null until Cove has read which one Whisparr uses. */
  source: MetadataSource | null;
  form: Pick<UseSettingsDraft, "draft" | "edit">;
}

interface Choice<T extends string> {
  readonly value: T;
  readonly label: string;
  readonly consequence: string;
}

const UPGRADE_CHOICES: readonly Choice<UpgradeBehavior>[] = [
  { value: "add", label: UPGRADE_KEEP_OTHERS, consequence: UPGRADE_OTHERS_STAY },
  {
    value: "replace",
    label: UPGRADE_KEEP_ONLY_THE_NEW_FILE,
    consequence: UPGRADE_OTHERS_LEAVE,
  },
];

const DELETED_CHOICES: readonly Choice<DeletedFileBehavior>[] = [
  {
    value: "unmonitor",
    label: DELETED_UNMONITOR,
    consequence: DELETED_UNMONITOR_CONSEQUENCE,
  },
  { value: "exclude", label: DELETED_EXCLUDE, consequence: DELETED_EXCLUDE_CONSEQUENCE },
  {
    value: "keepMonitored",
    label: DELETED_KEEP_MONITORED,
    consequence: DELETED_KEEP_MONITORED_CONSEQUENCE,
  },
];

const NEW_VIDEO_CHOICES: readonly Choice<NewVideoBehavior>[] = [
  {
    value: "doNothing",
    label: NEW_VIDEO_DO_NOTHING,
    consequence: NEW_VIDEO_DO_NOTHING_CONSEQUENCE,
  },
  { value: "link", label: NEW_VIDEO_LINK, consequence: NEW_VIDEO_LINK_CONSEQUENCE },
  {
    value: "addAndLink",
    label: NEW_VIDEO_ADD_AND_LINK,
    consequence: NEW_VIDEO_ADD_AND_LINK_CONSEQUENCE,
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
  qualityProfile,
  whisparrBase,
  source,
  form: { draft, edit },
}: Readonly<SettingsCardProps>) {
  return (
    <SectionCard title={SETTINGS_TITLE}>
      <QualityProfileRow {...qualityProfile} whisparrBase={whisparrBase} />
      <ChoiceRow
        title={UPGRADE_TITLE}
        help={UPGRADE_HELPER}
        choices={UPGRADE_CHOICES}
        value={draft.upgradeBehavior}
        onChange={(upgradeBehavior) => edit({ upgradeBehavior })}
      />
      <ChoiceRow
        title={DELETED_TITLE}
        help={DELETED_HELPER}
        choices={DELETED_CHOICES}
        value={draft.deletedFileBehavior}
        onChange={(deletedFileBehavior) => edit({ deletedFileBehavior })}
      />
      <ChoiceRow
        title={NEW_VIDEO_TITLE}
        help={newVideoHelp(source)}
        choices={NEW_VIDEO_CHOICES}
        value={draft.newVideoBehavior}
        onChange={(newVideoBehavior) => edit({ newVideoBehavior })}
      />
      <ChoiceRow
        title={PERFORMERS_TITLE}
        help={PERFORMERS_HELPER}
        choices={PERFORMER_CHOICES}
        value={draft.performersInWhisparr}
        onChange={(performersInWhisparr) => edit({ performersInWhisparr })}
      />
    </SectionCard>
  );
}

// Cove's stylesheet has no class for this width.
const SELECT_MAX_WIDTH_PX = 420;

function QualityProfileRow({
  field,
  choose,
  whisparrBase,
}: Readonly<UseQualityProfile & { whisparrBase: string }>) {
  const id = useId();
  const { problem, note } = field;
  const says = problem !== null || note !== null;
  return (
    <div className={`${ROW_CLASS} grid grid-cols-1 gap-x-6 gap-y-3 sm:grid-cols-3`}>
      {/* From the sm width on, the name stands level with the text in the select. */}
      <div className="sm:py-2 sm:pb-0">
        <h4 className={SUBTITLE_CLASS}>
          <label htmlFor={id}>{QUALITY_PROFILE_TITLE}</label>
        </h4>
        <p id={`${id}-help`} className={`mt-1 ${HELPER_CLASS}`}>
          {QUALITY_PROFILE_HELPER}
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
                aria-describedby={`${id}-consequence`}
                onChange={() => onChange(choice)}
                className="mt-1 accent-accent"
              />
              <div className="min-w-0">
                <label htmlFor={id} className="text-sm text-foreground">
                  {label}
                </label>
                <p id={`${id}-consequence`} className={HELPER_CLASS}>
                  {consequence}
                </p>
              </div>
            </div>
          );
        })}
      </div>
    </div>
  );
}
