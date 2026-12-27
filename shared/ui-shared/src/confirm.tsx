import { ConfirmDialog } from "@cove/runtime/components";

import { presentOverlay } from "./overlay";

/** For a bulk-action handler, which has no React tree to draw Cove's dialog in. */
export async function askToConfirm(
  question: {
    readonly title: string;
    readonly message: string;
    readonly confirmLabel: string;
    /** Cove defaults this to true, which paints the confirm button red. */
    readonly destructive: boolean;
  },
  opener?: Element | null,
): Promise<boolean> {
  const answer = await presentOverlay<true>(
    (finish) => (
      <ConfirmDialog
        open
        {...question}
        onConfirm={() => finish(true)}
        onCancel={() => finish(null)}
      />
    ),
    opener,
  );
  return answer === true;
}
