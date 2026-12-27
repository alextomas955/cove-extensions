/** The fields that say which source paths a rule matches, shared by the path rules of both kinds. */
import { Field, TextInput, Toggle } from "@cove-extensions/ui-shared";

import { RegexValidity } from "../common/ui/pathHints";
import type { ExcludeRule } from "./options";

export function PathPatternFields({
  pattern,
  isRegex,
  onChange,
}: Readonly<ExcludeRule & { onChange: (patch: Partial<ExcludeRule>) => void }>) {
  return (
    <>
      <Field label="Source path">
        {(id) => (
          <TextInput
            id={id}
            value={pattern}
            onChange={(v) => {
              onChange({ pattern: v });
            }}
            mono
            placeholder="Exact path or regex"
          />
        )}
      </Field>
      <Toggle
        label="Match as a regex"
        checked={isRegex}
        onChange={(v) => {
          onChange({ isRegex: v });
        }}
      />
      <RegexValidity pattern={pattern} isRegex={isRegex} />
    </>
  );
}
