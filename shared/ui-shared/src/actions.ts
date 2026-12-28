/** The part of Cove's bulk-action payload that the handlers read. */
export interface ActionPayload {
  entityType: string;
  entityIds: number[];
}

/** `cancelled` stops the message Cove shows after an action, and its refresh of every query. */
export type HandlerResult<TSuccess extends object = Record<string, never>> =
  { cancelled: true } | TSuccess;
