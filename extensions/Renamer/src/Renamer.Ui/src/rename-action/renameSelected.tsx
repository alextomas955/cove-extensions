/** Cove shows the error when this throws. */
import { presentOverlay, type ActionPayload, type HandlerResult } from "@cove-extensions/ui-shared";
import { renamerPreview, renamerRenameSelected } from "../wire";
import type { RenamerRequest } from "../wire";
import { RenameQuestion } from "./RenameQuestion";

export async function renameSelected(
  _action: unknown,
  payload: ActionPayload,
): Promise<HandlerResult> {
  const opener = document.activeElement;
  const requestBody = {
    entityType: payload.entityType,
    entityIds: payload.entityIds,
  } satisfies RenamerRequest;

  const { data: preview } = await renamerPreview({ body: requestBody, throwOnError: true });

  const confirmed = await presentOverlay<true>(
    (finish) => (
      <RenameQuestion
        items={preview.items}
        summary={preview.summary}
        onConfirm={() => finish(true)}
        onCancel={() => finish(null)}
      />
    ),
    opener,
  );
  if (confirmed === null) return { cancelled: true };

  await renamerRenameSelected({ body: requestBody, throwOnError: true });

  return {};
}
