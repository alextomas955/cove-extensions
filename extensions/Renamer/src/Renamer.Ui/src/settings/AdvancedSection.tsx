import type { SetOption } from "./useRenamerOptions";

import {
  optionsFor,
  type RenamerOptions,
  type CaseTransform,
  type ExcludeRule,
  type FieldReplaceRule,
} from "./options";
import {
  Field,
  FieldGroup,
  TextInput,
  NumberInput,
  Select,
  Toggle,
  SectionCard,
} from "@cove-extensions/ui-shared";
import { CollapsibleSection } from "../common/ui/cards";
import { SegmentedReplace, TagListInput } from "../common/ui/chips";
import { ObjectArrayEditor } from "../common/ui/collectionEditors";
import { ExampleSelect, type ExampleOption } from "../common/ui/ExampleSelect";
import { EntitySelectField } from "./EntitySelectField";
import { PathPatternFields } from "./PathPatternFields";
import { BARE_TOKENS } from "./templateTokens";
import { TokenAdvisory } from "./templateAdvisories";

const CASE_OPTIONS = optionsFor<CaseTransform>({
  none: "None",
  lower: "lowercase",
  title: "Title Case",
});

const TOKEN_OPTIONS: readonly { value: string; label: string }[] = BARE_TOKENS.map((token) => ({
  value: token,
  label: token,
}));

const SUFFIX_FORMAT_OPTIONS: readonly ExampleOption[] = [
  { value: " ({n})", example: "name (1).mp4" },
  { value: "_{n}", example: "name_1.mp4" },
  { value: " - {n}", example: "name - 1.mp4" },
];

interface AdvancedSectionProps {
  options: RenamerOptions;
  set: SetOption;
}

export function AdvancedSection({ options, set }: Readonly<AdvancedSectionProps>) {
  return (
    <SectionCard title="Advanced">
      {/* Checked before any routing rule: a match is neither renamed nor moved. */}
      <CollapsibleSection
        title="Excludes"
        summary="Skip items by tag, studio, or source path, before any routing"
      >
        <EntitySelectField
          entityType="tag"
          label="Exclude by tag"
          labelStyle="group"
          values={options.excludeTagIds}
          onChange={(v) => set("excludeTagIds", v)}
          placeholder="Search tags…"
        />

        <EntitySelectField
          entityType="studio"
          label="Exclude by studio"
          labelStyle="group"
          values={options.excludeStudioIds}
          onChange={(v) => set("excludeStudioIds", v)}
          placeholder="Search studios…"
        />

        <FieldGroup label="Exclude by source path" labelStyle="group">
          <ObjectArrayEditor<ExcludeRule>
            rows={options.excludePaths}
            onChange={(rows) => set("excludePaths", rows)}
            makeRow={() => ({ pattern: "", isRegex: false })}
            renderRow={(row, _i, update) => (
              <PathPatternFields pattern={row.pattern} isRegex={row.isRegex} onChange={update} />
            )}
            addLabel="Add exclude rule"
          />
        </FieldGroup>
      </CollapsibleSection>

      <CollapsibleSection
        title="Clean up the name"
        summary="Illegal-character and space handling, case, ASCII"
      >
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
          <FieldGroup label="Illegal characters">
            <SegmentedReplace
              value={options.illegalReplacement}
              onChange={(v) => set("illegalReplacement", v)}
              stripLabel="Remove"
              replaceLabel="Replace with"
              replaceHelper="Leave it empty to remove them."
              inputPlaceholder="e.g. _"
              ariaLabel="Illegal characters"
            />
          </FieldGroup>
          <FieldGroup label="Space replacement">
            <SegmentedReplace
              value={options.spaceReplacement}
              onChange={(v) => set("spaceReplacement", v)}
              stripLabel="Keep spaces"
              replaceLabel="Replace with"
              replaceHelper="Each space becomes this."
              inputPlaceholder="e.g. _ or ."
              ariaLabel="Space replacement"
            />
          </FieldGroup>
          <Field label="Remove characters">
            {(id) => (
              <TextInput
                id={id}
                value={options.removeCharacters}
                onChange={(v) => set("removeCharacters", v)}
                placeholder="e.g. ,#"
              />
            )}
          </Field>
          <Field label="Case">
            {(id) => (
              <Select
                id={id}
                value={options.case}
                onChange={(v) => set("case", v)}
                options={CASE_OPTIONS}
              />
            )}
          </Field>
        </div>
        <Toggle
          label="Convert accents to plain ASCII"
          checked={options.asciiTransliterate}
          onChange={(v) => set("asciiTransliterate", v)}
        />
        <Toggle
          label="Normalize punctuation to ASCII"
          checked={options.normalizePunctuation}
          onChange={(v) => set("normalizePunctuation", v)}
          helper="Replaces curly quotes, long dashes and ellipses with plain characters."
        />
      </CollapsibleSection>

      {/* Applied to a token's value before the template renders. */}
      <CollapsibleSection
        title="Change token values"
        summary="Find and replace, leading articles, studio and performer names, repeated folders"
      >
        <FieldGroup
          label="Per-token replacements"
          labelStyle="group"
          helper="Find and replace inside a single token's value."
          helperPosition="above"
        >
          <ObjectArrayEditor<FieldReplaceRule>
            rows={options.fieldReplacers}
            onChange={(rows) => set("fieldReplacers", rows)}
            makeRow={() => ({ targetToken: TOKEN_OPTIONS[0].value, find: "", replace: "" })}
            renderRow={(row, _i, update) => {
              // A stored rule can name a token outside the list. It is added as an option, so the
              // select shows what is stored.
              const tokenOptions = TOKEN_OPTIONS.some((o) => o.value === row.targetToken)
                ? TOKEN_OPTIONS
                : [
                    ...TOKEN_OPTIONS,
                    { value: row.targetToken, label: `${row.targetToken} (unknown)` },
                  ];
              return (
                <>
                  <Field label="Target token">
                    {(id) => (
                      <Select
                        id={id}
                        value={row.targetToken}
                        onChange={(v) => update({ targetToken: v })}
                        options={tokenOptions}
                      />
                    )}
                  </Field>
                  <Field label="Find" helper="Literal text to match. Empty does nothing.">
                    {(id, describedBy) => (
                      <TextInput
                        id={id}
                        describedBy={describedBy}
                        value={row.find}
                        onChange={(v) => update({ find: v })}
                        placeholder="Text to find"
                      />
                    )}
                  </Field>
                  <Field label="Replace with">
                    {(id) => (
                      <TextInput
                        id={id}
                        value={row.replace}
                        onChange={(v) => update({ replace: v })}
                        placeholder="Replacement (blank to remove)"
                      />
                    )}
                  </Field>
                </>
              );
            }}
            addLabel="Add replacement"
          />
        </FieldGroup>

        <div>
          <Toggle
            label="Remove a leading article from the title"
            checked={options.stripLeadingArticles}
            onChange={(v) => set("stripLeadingArticles", v)}
            helper="Removed once, from the start of the title."
          />
          <div className="mt-2">
            <TagListInput
              values={options.articles}
              onChange={(v) => set("articles", v)}
              placeholder="Add article, press Enter"
              ariaLabel="Articles"
            />
          </div>
        </div>

        <Toggle
          label="Remove spaces from studio names"
          checked={options.squeezeStudioNames}
          onChange={(v) => set("squeezeStudioNames", v)}
        />
        <Toggle
          label="Drop a performer already in the title"
          checked={options.preventTitlePerformer}
          onChange={(v) => set("preventTitlePerformer", v)}
          helper="Only when the name appears as a whole word."
        />
        <Toggle
          label="Collapse repeated folder segments"
          checked={options.preventConsecutiveSegments}
          onChange={(v) => set("preventConsecutiveSegments", v)}
          helper="Affects the folder path, not the filename."
        />
      </CollapsibleSection>

      <CollapsibleSection
        title="Length and duplicate names"
        summary="Length caps, what to drop when too long, duplicate suffix"
      >
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
          <Field label="Filename max length">
            {(id) => (
              <NumberInput
                id={id}
                value={options.filenameMax}
                min={1}
                onChange={(v) => set("filenameMax", v)}
              />
            )}
          </Field>
          <Field label="Full-path max length">
            {(id) => (
              <NumberInput
                id={id}
                value={options.fullPathMax}
                min={1}
                onChange={(v) => set("fullPathMax", v)}
              />
            )}
          </Field>
        </div>
        <FieldGroup
          label="Drop order"
          helper="When the name is too long, these fields are dropped in this order."
          helperPosition="above"
        >
          <div className="space-y-2">
            <TagListInput
              values={options.dropOrder}
              onChange={(v) => set("dropOrder", v)}
              ordered
              suggestions={BARE_TOKENS}
              placeholder="Type to add a token"
              ariaLabel="Drop order"
            />
            <TokenAdvisory values={options.dropOrder} />
          </div>
        </FieldGroup>
        <FieldGroup
          label="Duplicate suffix format"
          helper="{n} is added only when a name already exists."
        >
          <ExampleSelect
            value={options.duplicateSuffixFormat}
            onChange={(v) => set("duplicateSuffixFormat", v)}
            options={SUFFIX_FORMAT_OPTIONS}
            customPlaceholder=" ({n})"
            ariaLabel="Duplicate suffix format"
          />
        </FieldGroup>
      </CollapsibleSection>

      <CollapsibleSection
        title="Files at once"
        summary="How many files are copied or renamed at once"
      >
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
          <Field
            label="Copies between drives"
            helper="Keep 1 unless both drives are SSDs, then try 4 to 8."
          >
            {(id, describedBy) => (
              <NumberInput
                id={id}
                describedBy={describedBy}
                value={options.crossVolumeConcurrency}
                min={1}
                max={16}
                onChange={(v) => set("crossVolumeConcurrency", v)}
              />
            )}
          </Field>
          <Field label="Renames on one drive" helper="These are instant, so the default is fine.">
            {(id, describedBy) => (
              <NumberInput
                id={id}
                describedBy={describedBy}
                value={options.sameVolumeConcurrency}
                min={1}
                max={16}
                onChange={(v) => set("sameVolumeConcurrency", v)}
              />
            )}
          </Field>
        </div>
      </CollapsibleSection>
    </SectionCard>
  );
}
