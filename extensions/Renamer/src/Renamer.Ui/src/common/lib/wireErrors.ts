/**
 * Registers the shared error interceptor over this extension's generated client, so a refusal
 * reaches a `catch` as an `ApiError` carrying the status the server sent.
 *
 * Registered by importing this module for its effect, from the bundle entry, so it is in place
 * before any surface renders.
 */
import { hostErrorInterceptor } from "@cove-extensions/ui-shared/extensionRequest";

import { client } from "../../wire/client.gen";

client.interceptors.error.use(hostErrorInterceptor());
