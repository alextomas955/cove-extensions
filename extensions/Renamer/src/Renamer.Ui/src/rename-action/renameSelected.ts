/** Cove shows the error when this throws. */
import { askToConfirm, type ActionPayload, type HandlerResult } from "@cove-extensions/ui-shared";
import { renamerPreview, renamerRenameSelected } from "../wire";
import { buildConfirmSummary } from "./confirmSummaryLogic";
import type { RenamerRequest } from "../wire";

export async function renameSelected(
  _action: unknown,
  payload: ActionPayload,
): Promise<HandlerResult> {
  const opener = document.activeElement;
  const requestBody = {
    entityType: payload.entityType,
    entityIds: payload.entityIds,
  } satisfies RenamerRequest;

  const { data: response } = await renamerPreview({ body: requestBody, throwOnError: true });

  const { title, message, willRenameCount } = buildConfirmSummary(response.items, response.summary);
  const renames = willRenameCount > 0;

  const confirmed = await askToConfirm(
    { title, message, confirmLabel: renames ? "Rename" : "Close", destructive: false },
    opener,
  );
  if (!confirmed || !renames) {
    return { cancelled: true };
  }

  await renamerRenameSelected({ body: requestBody, throwOnError: true });

  return {};
}
