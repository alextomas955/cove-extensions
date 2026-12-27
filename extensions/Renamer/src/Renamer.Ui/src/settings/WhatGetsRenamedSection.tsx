import type { SetOption } from "./useRenamerOptions";
import { type RenamerOptions } from "./options";
import { FieldGroup, SectionCard, Toggle } from "@cove-extensions/ui-shared";
import { TagListInput } from "../common/ui/chips";
import { BARE_TOKENS } from "./templateLogic";
import { TokenAdvisory } from "./templateAdvisories";

interface WhatGetsRenamedSectionProps {
  options: RenamerOptions;
  set: SetOption;
}

export function WhatGetsRenamedSection({ options, set }: Readonly<WhatGetsRenamedSectionProps>) {
  return (
    <SectionCard title="What gets renamed">
      <Toggle
        label="Only rename organized items"
        helper="Skips anything not marked organized, unless an unorganized destination is set."
        checked={options.onlyOrganized}
        onChange={(v) => {
          set("onlyOrganized", v);
        }}
      />
      <Toggle
        label="Use filename as title when none is set"
        checked={options.filenameAsTitle}
        onChange={(v) => {
          set("filenameAsTitle", v);
        }}
        helper="The filename without its extension, saved onto the item so later renames read the stored title."
      />
      <FieldGroup
        label="Required fields"
        labelStyle="group"
        helper="An item missing any of these is skipped."
        helperPosition="above"
      >
        <div className="space-y-2">
          <TagListInput
            values={options.requiredFields}
            onChange={(v) => {
              set("requiredFields", v);
            }}
            suggestions={BARE_TOKENS}
            placeholder="Type to add a token"
            ariaLabel="Required fields"
          />
          <TokenAdvisory values={options.requiredFields} />
        </div>
      </FieldGroup>
    </SectionCard>
  );
}
