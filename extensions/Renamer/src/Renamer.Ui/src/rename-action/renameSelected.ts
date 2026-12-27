/**
 * Cove gives an action handler no dialog API, so the question is `window.confirm`. Cove shows the
 * error when this throws.
 */
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";
import { renamerPreview, renamerRenameSelected } from "../wire";
import { buildConfirmSummary } from "./confirmSummaryLogic";
import type { RenamerRequest } from "../wire";

export async function renameSelected(
  _action: unknown,
  payload: ActionPayload,
): Promise<HandlerResult> {
  const requestBody = {
    entityType: payload.entityType,
    entityIds: payload.entityIds,
  } satisfies RenamerRequest;

  const { data: response } = await renamerPreview({ body: requestBody, throwOnError: true });

  const { text, willRenameCount } = buildConfirmSummary(response.items, response.summary);

  if (!window.confirm(text)) {
    return { cancelled: true };
  }
  if (willRenameCount === 0) {
    return { cancelled: true };
  }

  await renamerRenameSelected({ body: requestBody, throwOnError: true });

  return {};
}
