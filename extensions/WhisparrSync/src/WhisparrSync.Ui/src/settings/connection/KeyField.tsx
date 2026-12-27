/** The field of the API key, with the pill that says a key is stored. */
import { INPUT_CLASS, StatusPill } from "@cove-extensions/ui-shared";

import { StateGlyph } from "../../common/ui/StateGlyph";
import { KEY_IS_SET } from "./connectionCopy";

/**
 * The width the key pill draws at, measured against the host's own stylesheet, and the offset it is
 * inset by. The host's `pr-*` scale stops short of their sum, so the field's right padding is an
 * inline value and lives here with the pill it has to clear.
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
        // Browsers ignore `off` on a password field and fill it with a credential saved for this
        // origin, which here is the password the user signs in to Cove with. A filled field reads
        // as a typed key, so the page offers to save it and a press would store it as the Whisparr
        // key. `new-password` is the value that suppresses that fill.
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
