/** The one notice a screen shows for a reason its controls share. */
import { TriangleAlert } from "lucide-react";
import { hueColor, StatusText, useLightScheme } from "@cove-extensions/ui-shared";

import { PlaceSentence } from "./PlaceSentence";

export function RefusalNotice({
  reason,
  coveLinks,
}: Readonly<{
  reason: string;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
}>) {
  const light = useLightScheme();
  // Carried on a mark and a line of text rather than a panel of its own. Every screen this appears
  // on already stacks panels, and a third one between them reads as another section instead of as a
  // remark about the one below it. The host emits no tinted amber surface, so a notice that wanted
  // its own field would have to ship CSS.
  return (
    <div role="note" className="flex items-start gap-2" style={{ color: hueColor("amber", light) }}>
      <TriangleAlert className="mt-0.5 h-3.5 w-3.5 shrink-0" aria-hidden="true" />
      <StatusText kind="warning">
        <PlaceSentence sentence={reason} coveLinks={coveLinks} />
      </StatusText>
    </div>
  );
}
