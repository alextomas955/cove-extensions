import type { SetOption } from "./useRenamerOptions";
import type { RefObject } from "react";

import { CONTAINING_ROOT, type RenamerOptions, type LibraryPathsState } from "./options";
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
  library: LibraryPathsState;
}

export function FilenameSection({
  options,
  set,
  insertToken,
  filenameRef,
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
          <TemplateAdvisories value={options.filenameTemplate} />
          <TokenLegend onInsert={insertToken} templates={templatesOf(options)} />
        </CardSection>

        <CardSection
          title="Where files go"
          description="A rename also moves the file here. You can set another folder for each kind below."
          divided
        >
          <DestinationField
            value={{ root: options.folderRoot, template: options.folderTemplate }}
            onChange={(destination) => {
              set("folderRoot", destination.root);
              set("folderTemplate", destination.template);
            }}
            library={library}
            helper={
              options.folderRoot === CONTAINING_ROOT
                ? "Leave it empty to keep each file in its folder."
                : "Leave it empty to move files directly into the library path."
            }
          />
          <PerKindRows options={options} set={set} library={library} />
        </CardSection>
      </SectionCard>
    </div>
  );
}
