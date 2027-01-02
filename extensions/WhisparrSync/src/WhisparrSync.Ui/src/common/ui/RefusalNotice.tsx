import { TriangleAlert } from "lucide-react";
import { hueColor, StatusText, useLightScheme } from "@cove-extensions/ui-shared";

import { PlaceSentence } from "./PlaceSentence";

export function RefusalNotice({
  reason,
  size,
}: Readonly<{
  reason: string;
  size?: "xs" | "sm";
}>) {
  const light = useLightScheme();
  // A line and not a panel: these screens already stack panels, and one more reads as another
  // section.
  return (
    <div role="note" className="flex items-start gap-2" style={{ color: hueColor("amber", light) }}>
      <TriangleAlert className="mt-0.5 h-3.5 w-3.5 shrink-0" aria-hidden="true" />
      <StatusText kind="warning" size={size}>
        <PlaceSentence sentence={reason} />
      </StatusText>
    </div>
  );
}
