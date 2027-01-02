/** The cards stand in the order in which the server tries the rules. Moving a card changes no result. */
import type { SetOption } from "./useRenamerOptions";
import { useState } from "react";

import {
  NO_DESTINATION,
  type LibraryPathsState,
  type RenamerOptions,
  type PathDestinationRule,
} from "./options";
import { FieldGroup, Toggle, SectionCard, StatusText } from "@cove-extensions/ui-shared";
import { extensionShapeAdvisory } from "../common/lib/valueShapes";
import { GroupCard, ToggleHeaderCard } from "../common/ui/cards";
import { TagListInput } from "../common/ui/chips";
import { ObjectArrayEditor } from "../common/ui/collectionEditors";
import { DestinationField } from "./DestinationField";
import { EntityDestinationsEditor } from "./EntityDestinationsEditor";
import { PathPatternFields } from "./PathPatternFields";
import { useOrphanedRules } from "./useOrphanedRules";

function normalizeSidecarExtension(raw: string): string {
  let v = raw.trim();
  if (v.startsWith(".")) v = v.slice(1);
  return v.toLowerCase();
}

interface DestinationRoutingSectionProps {
  options: RenamerOptions;
  set: SetOption;
  library: LibraryPathsState;
}

export function DestinationRoutingSection({
  options,
  set,
  library,
}: Readonly<DestinationRoutingSectionProps>) {
  // The text before Enter commits it, for the advisory.
  const [sidecarLiveInput, setSidecarLiveInput] = useState("");
  // For a switch the user never used. Read once, so that removing the last rule does not turn it off.
  const [hadRules] = useState({
    studio: Object.keys(options.studioDestinations).length > 0,
    tag: Object.keys(options.tagDestinations).length > 0,
    path: options.pathDestinations.length > 0,
  });
  const orphaned = useOrphanedRules();

  return (
    <SectionCard
      title="Destination routing"
      description='The first match is used: unorganized, tag, studio, then source path. Without a match, the file goes to the folder for its kind, or to the default in "Where files go".'
    >
      <ToggleHeaderCard
        title="Unorganized destination"
        description='Send unorganized items to their own destination. When this is off, "Only rename organized items" decides whether they are skipped.'
        enabled={options.unorganizedDestination !== null}
        onToggle={(on) => {
          // Off is null and not an empty destination: only null falls through to the
          // only-organized rule.
          set("unorganizedDestination", on ? { ...NO_DESTINATION } : null);
        }}
      >
        {options.unorganizedDestination === null ? null : (
          <DestinationField
            value={options.unorganizedDestination}
            onChange={(destination) => set("unorganizedDestination", destination)}
            library={library}
          />
        )}
      </ToggleHeaderCard>

      <ToggleHeaderCard
        title="Per-tag destinations"
        description="Send a tag's items to their own destination."
        enabled={options.routeByTag ?? hadRules.tag}
        onToggle={(on) => set("routeByTag", on)}
      >
        <EntityDestinationsEditor
          entityType="tag"
          map={options.tagDestinations}
          onChange={(m) => set("tagDestinations", m)}
          library={library}
          orphaned={orphaned.tags}
        />
      </ToggleHeaderCard>

      <ToggleHeaderCard
        title="Per-studio destinations"
        description="Send a studio's items to their own destination."
        enabled={options.routeByStudio ?? hadRules.studio}
        onToggle={(on) => set("routeByStudio", on)}
      >
        <EntityDestinationsEditor
          entityType="studio"
          map={options.studioDestinations}
          onChange={(m) => set("studioDestinations", m)}
          library={library}
          orphaned={orphaned.studios}
        />
      </ToggleHeaderCard>

      <ToggleHeaderCard
        title="Source-path destinations"
        description="Match a source path to a destination. Exact paths are tried first, then each regex from top to bottom."
        enabled={options.routeByPath ?? hadRules.path}
        onToggle={(on) => set("routeByPath", on)}
      >
        <div>
          <ObjectArrayEditor<PathDestinationRule>
            rows={options.pathDestinations}
            onChange={(rows) => set("pathDestinations", rows)}
            makeRow={() => ({ pattern: "", dest: { ...NO_DESTINATION }, isRegex: false })}
            renderRow={(row, _i, update) => (
              <>
                <PathPatternFields pattern={row.pattern} isRegex={row.isRegex} onChange={update} />
                <DestinationField
                  value={row.dest}
                  onChange={(destination) => update({ dest: destination })}
                  library={library}
                />
              </>
            )}
            addLabel="Add path rule"
            ordered
          />
        </div>
      </ToggleHeaderCard>

      <GroupCard
        title="Sidecar files"
        description="Subtitles are renamed and moved with their video. To include other files with the same name, such as nfo files, add their extensions. An existing file is never overwritten."
      >
        <FieldGroup label="Extensions to include">
          <TagListInput
            values={options.associatedExtensions}
            onChange={(v) => set("associatedExtensions", v)}
            placeholder="Add an extension, press Enter"
            ariaLabel="Extensions to include"
            normalize={normalizeSidecarExtension}
            onReject={(candidate) => !/^[a-z0-9]+$/.test(candidate)}
            onLiveChange={(raw) => setSidecarLiveInput(raw)}
          />
          {(() => {
            const advisory = extensionShapeAdvisory(normalizeSidecarExtension(sidecarLiveInput));
            return advisory ? <StatusText kind="warning">{advisory}</StatusText> : null;
          })()}
        </FieldGroup>
      </GroupCard>

      <div className="rounded-xl border border-border bg-card p-4">
        <Toggle
          label="Delete the source folder when a move leaves it empty"
          checked={options.removeEmptyFolder}
          onChange={(v) => set("removeEmptyFolder", v)}
          helper="Deletes only empty folders, and never a library path or a drive root. Undo can't move files back to a deleted folder until you create it again."
        />
      </div>
    </SectionCard>
  );
}
