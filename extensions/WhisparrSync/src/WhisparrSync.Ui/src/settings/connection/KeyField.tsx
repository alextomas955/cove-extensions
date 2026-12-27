import { INPUT_CLASS, StatusPill } from "@cove-extensions/ui-shared";

import { StateGlyph } from "../../common/ui/StateGlyph";
import { KEY_IS_SET } from "./connectionCopy";

/**
 * The measured width of the key pill. Cove's `pr-*` scale stops short of what the field needs to
 * clear it, so the padding is an inline value.
 */
const KEY_PILL_WIDTH_PX = 118;

const KEY_PILL_OFFSET_PX = 8;

const KEY_FIELD_PADDING_RIGHT_PX = KEY_PILL_WIDTH_PX + KEY_PILL_OFFSET_PX + 8;

export function KeyField({
  id,
  describedBy,
  invalid,
  value,
  keyIsSet,
  onChange,
}: Readonly<{
  /** The id the enclosing `Field` owns, so the label names this input. */
  id: string;
  describedBy: string | undefined;
  invalid: boolean;
  value: string;
  keyIsSet: boolean;
  onChange: (next: string) => void;
}>) {
  return (
    <div className="relative">
      <input
        id={id}
        aria-describedby={describedBy}
        aria-invalid={invalid ? true : undefined}
        type="password"
        value={value}
        onChange={(e) => {
          onChange(e.target.value);
        }}
        className={INPUT_CLASS}
        style={keyIsSet ? { paddingRight: `${KEY_FIELD_PADDING_RIGHT_PX}px` } : undefined}
        // Browsers ignore `off` on a password field and fill in the password saved for this origin,
        // which is the user's Cove password. A filled field reads as a typed key, and a save would
        // store it.
        autoComplete="new-password"
      />
      {keyIsSet ? (
        // `-translate-y-1/2` sets `translate`, not `transform`. The pill takes no pointer events, so
        // a press over it reaches the field beneath.
        <span className="pointer-events-none absolute top-1/2 right-2 -translate-y-1/2">
          <StatusPill variant="gray" icon={<StateGlyph iconKey="check" />}>
            {KEY_IS_SET}
          </StatusPill>
        </span>
      ) : null}
    </div>
  );
}
