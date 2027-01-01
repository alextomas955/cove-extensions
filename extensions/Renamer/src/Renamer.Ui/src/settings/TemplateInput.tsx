import { createContext, useContext, useRef, type RefObject } from "react";

import { TextInput } from "@cove-extensions/ui-shared";

/** Told which template field has the cursor. A selected token goes into the last one. */
export const TemplateFocusContext = createContext<(field: HTMLInputElement | null) => void>(
  () => undefined,
);

export function TemplateInput({
  id,
  describedBy,
  value,
  onChange,
  placeholder,
  inputRef,
}: Readonly<{
  id: string;
  describedBy?: string;
  value: string;
  onChange: (value: string) => void;
  placeholder: string;
  inputRef?: RefObject<HTMLInputElement | null>;
}>) {
  const ownRef = useRef<HTMLInputElement>(null);
  const ref = inputRef ?? ownRef;
  const reportFocus = useContext(TemplateFocusContext);
  return (
    <TextInput
      id={id}
      describedBy={describedBy}
      value={value}
      onChange={onChange}
      onFocus={() => reportFocus(ref.current)}
      inputRef={ref}
      mono
      placeholder={placeholder}
    />
  );
}

export function insertAtCursor(field: HTMLInputElement, text: string) {
  const end = field.value.length;
  field.setRangeText(text, field.selectionStart ?? end, field.selectionEnd ?? end, "end");
  // React takes the new value from this event, as after a key press.
  field.dispatchEvent(new Event("input", { bubbles: true }));
  field.focus();
}
