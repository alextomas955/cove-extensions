/**
 * The "Filename & folder" card. It owns the `col-span-2` grid cell, so the card sits beside the
 * sticky live-preview column.
 */
import type { SetOption } from "./useRenamerOptions";
import type { Ref, RefObject } from "react";

import { type RenamerOptions, type LibraryPathsState } from "./options";
import { Field, TextInput, SectionCard, CardSection } from "@cove-extensions/ui-shared";
import { Chip } from "../common/ui/chips";
import { DestinationField } from "./DestinationField";
import { PerKindRows } from "./PerKindRows";
import { TokenLegend } from "./TokenLegend";
import { TemplateAdvisories } from "./templateAdvisories";
import { PRESETS } from "./presets";

function PresetRow({ onApply }: Readonly<{ onApply: (filenameTemplate: string) => void }>) {
  return (
    <div>
      <span className="mb-1 block text-xs font-medium uppercase tracking-wide text-muted">
        Presets
      </span>
      <div className="flex flex-wrap gap-1">
        {PRESETS.map((p) => (
          <Chip
            key={p.label}
            selected={false}
            title={p.filenameTemplate}
            onClick={() => {
              onApply(p.filenameTemplate);
            }}
          >
            {p.label}
          </Chip>
        ))}
      </div>
    </div>
  );
}

interface FilenameSectionProps {
  options: RenamerOptions;
  set: SetOption;
  insertToken: (token: string) => void;
  filenameRef: Ref<HTMLInputElement>;
  folderRef: Ref<HTMLInputElement>;
  activeTemplateRef: RefObject<"filename" | "folder">;
  emptySamples: string[];
  /** Cove's library paths, so the default destination offers them as choices. */
  library: LibraryPathsState;
}

export function FilenameSection({
  options,
  set,
  insertToken,
  filenameRef,
  folderRef,
  activeTemplateRef,
  emptySamples,
  library,
}: Readonly<FilenameSectionProps>) {
  return (
    <div className="col-span-2">
      <SectionCard title="Filename & folder">
        <CardSection title="Filename" description="Pick a preset or write your own.">
          <PresetRow
            onApply={(t) => {
              set("filenameTemplate", t);
            }}
          />
          <Field label="Filename template">
            {(id) => (
              <TextInput
                id={id}
                value={options.filenameTemplate}
                onChange={(v) => {
                  set("filenameTemplate", v);
                }}
                onFocus={() => (activeTemplateRef.current = "filename")}
                inputRef={filenameRef}
                mono
                placeholder="$title"
              />
            )}
          </Field>
          <TemplateAdvisories value={options.filenameTemplate} emptySamples={emptySamples} />
          <TokenLegend
            onInsert={insertToken}
            filenameTemplate={options.filenameTemplate}
            folderTemplate={options.folderTemplate}
          />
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
            templateRef={folderRef}
            onTemplateFocus={() => (activeTemplateRef.current = "folder")}
          />
          <PerKindRows options={options} set={set} library={library} />
        </CardSection>
      </SectionCard>
    </div>
  );
}
