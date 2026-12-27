/**
 * Takes effect on import: a refused request then reaches a `catch` as an `ApiError` with the status
 * the server sent.
 */
import { hostErrorInterceptor } from "@cove-extensions/ui-shared/extensionRequest";

import { client } from "../../wire/client.gen";

client.interceptors.error.use(hostErrorInterceptor());
