import type { SetOption } from "./useRenamerOptions";
import type { RefObject } from "react";

import { type RenamerOptions, type LibraryPathsState } from "./options";
import { Field, FieldGroup, SectionCard, CardSection } from "@cove-extensions/ui-shared";
import { Chip } from "../common/ui/chips";
import { DestinationField } from "./DestinationField";
import { PerKindRows } from "./PerKindRows";
import { TokenLegend } from "./TokenLegend";
import { TemplateAdvisories } from "./templateAdvisories";
import { TemplateInput } from "./TemplateInput";
import { templatesOf } from "./templateTokens";
import { PRESETS } from "./presets";

function PresetRow({ onApply }: Readonly<{ onApply: (filenameTemplate: string) => void }>) {
  return (
    <FieldGroup label="Presets">
      <div className="flex flex-wrap gap-1">
        {PRESETS.map((p) => (
          <Chip
            key={p.label}
            selected={false}
            title={p.filenameTemplate}
            onClick={() => onApply(p.filenameTemplate)}
          >
            {p.label}
          </Chip>
        ))}
      </div>
    </FieldGroup>
  );
}

interface FilenameSectionProps {
  options: RenamerOptions;
  set: SetOption;
  insertToken: (token: string) => void;
  filenameRef: RefObject<HTMLInputElement | null>;
  emptySamples: string[];
  library: LibraryPathsState;
}

export function FilenameSection({
  options,
  set,
  insertToken,
  filenameRef,
  emptySamples,
  library,
}: Readonly<FilenameSectionProps>) {
  return (
    <div className="lg:col-span-2">
      <SectionCard title="Filename & folder">
        <CardSection title="Filename" description="Pick a preset or write your own.">
          <PresetRow onApply={(t) => set("filenameTemplate", t)} />
          <Field label="Filename template">
            {(id) => (
              <TemplateInput
                id={id}
                value={options.filenameTemplate}
                onChange={(v) => set("filenameTemplate", v)}
                inputRef={filenameRef}
                placeholder="$title"
              />
            )}
          </Field>
          <TemplateAdvisories value={options.filenameTemplate} emptySamples={emptySamples} />
          <TokenLegend onInsert={insertToken} templates={templatesOf(options)} />
        </CardSection>

        <CardSection
          title="Where files go"
          description="Renaming moves the file here. Every kind follows this unless it overrides it below."
          divided
        >
          <DestinationField
            value={{ root: options.folderRoot, template: options.folderTemplate }}
            onChange={(destination) => {
              set("folderRoot", destination.root);
              set("folderTemplate", destination.template);
            }}
            library={library}
            helper="Blank renames in place, without moving the file."
          />
          <PerKindRows options={options} set={set} library={library} />
        </CardSection>
      </SectionCard>
    </div>
  );
}
