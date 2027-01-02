import type { CSSProperties } from "react";

/**
 * Makes a control in a line of text 44 px high for a finger below 640 px. The line keeps its height,
 * because the margin takes back what the padding adds. Inline, because Cove's stylesheet has no such
 * class.
 *
 * @param by in pixels: 44 less the height of the control, halved
 */
export function reach(by: number): CSSProperties {
  return {
    paddingBlock: `clamp(0px, (40rem - 100vw) * 999, ${String(by)}px)`,
    marginBlock: `clamp(-${String(by)}px, (100vw - 40rem) * 999, 0px)`,
  };
}
