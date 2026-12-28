/**
 * Drawn in place of a state while a run works through the entity. A run can refuse any one of them,
 * so this claims no outcome.
 */
import { Spinner, StatusPill } from "@cove-extensions/ui-shared";

import { WORKING_IN_WHISPARR } from "./copy";

export function WorkingChip() {
  return (
    <StatusPill
      variant="gray"
      title={WORKING_IN_WHISPARR}
      icon={<Spinner className="h-3.5 w-3.5" />}
    >
      {WORKING_IN_WHISPARR}
    </StatusPill>
  );
}
