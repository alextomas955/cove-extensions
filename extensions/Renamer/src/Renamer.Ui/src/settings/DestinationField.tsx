/**
 * The user picks a library path and never types one, because Cove owns them and a typed copy would
 * go stale.
 */
import type { Ref } from "react";

import { Field, Select, TextInput, StatusText } from "@cove-extensions/ui-shared";

import { PathShapeHint } from "../common/ui/pathHints";
import { TemplateAdvisories } from "./templateAdvisories";

import {
  CONTAINING_ROOT,
  CONTAINING_ROOT_LABEL,
  destinationPicker,
  type Destination,
  type LibraryPathsState,
} from "./options";

interface DestinationFieldProps {
  value: Destination;
  onChange: (value: Destination) => void;
  library: LibraryPathsState;
  /** Omit it inside a row that already names itself. */
  label?: string;
  helper?: string;
  templateRef?: Ref<HTMLInputElement>;
  onTemplateFocus?: () => void;
}

export function DestinationField({
  value,
  onChange,
  library,
  label = "Folder template",
  helper,
  templateRef,
  onTemplateFocus,
}: Readonly<DestinationFieldProps>) {
  const { chosen, stale, showPicker, notice } = destinationPicker(value.root, library);

  const options = [
    { value: CONTAINING_ROOT, label: CONTAINING_ROOT_LABEL },
    ...library.paths.map((path) => ({ value: path, label: path })),
    // An option of its own, so that the select shows the stored root and not "the file's own
    // library path", which is another destination.
    ...(stale ? [{ value: value.root, label: `${value.root} (no longer a library path)` }] : []),
  ];

  const rootField = (
    <Field label="Under">
      {(id) => (
        <>
          <Select
            id={id}
            // The path as Cove spells it, so that a root stored with other slashes still selects
            // it. The stored value stays, because the user made no edit.
            value={chosen ?? value.root}
            onChange={(root) => onChange({ ...value, root })}
            options={options}
          />
          {stale ? (
            <StatusText kind="error">
              This root is no longer one of Cove&apos;s library paths, so the rule is skipped. Pick
              another.
            </StatusText>
          ) : null}
        </>
      )}
    </Field>
  );

  const templateField = (
    <Field label={label} helper={helper}>
      {(id, describedBy) => (
        <>
          <TextInput
            id={id}
            describedBy={describedBy}
            value={value.template}
            onChange={(template) => onChange({ ...value, template })}
            onFocus={onTemplateFocus}
            inputRef={templateRef}
            mono
            placeholder="$studio/$year"
          />
          {/* Reworded and not hidden when there is no picker: this is the only line that says a
              typed path becomes folder names. */}
          <PathShapeHint
            value={value.template}
            message={
              showPicker
                ? "This is a folder template, not a path. Pick the root beside it instead."
                : "This is a folder template, not a path. The whole thing becomes folder names under this destination's root."
            }
          />
          {value.template.includes("\\") ? (
            <StatusText kind="warning">
              Use / between folders. A \ doesn&apos;t start a new folder.
            </StatusText>
          ) : null}
          <TemplateAdvisories value={value.template} />
        </>
      )}
    </Field>
  );

  return (
    <>
      {notice === "unreadable" ? (
        <StatusText kind="warning">
          Couldn&apos;t read Cove&apos;s library paths, so this rule can&apos;t be checked. Reload
          the page to try again.
        </StatusText>
      ) : null}
      {notice === "no-library-paths" ? (
        <StatusText kind="warning">
          Cove has no library paths configured, so there is nowhere to move files to. Add one in
          Cove&apos;s settings.
        </StatusText>
      ) : null}
      {showPicker ? (
        <div className="grid gap-4 md:grid-cols-2">
          {rootField}
          {templateField}
        </div>
      ) : (
        templateField
      )}
    </>
  );
}
