/**
 * The generated client's runtime configuration, named by `runtimeConfigPath` in the wire generator
 * and called once as that client is created. It lays the shared host binding over the generated
 * defaults, so nothing generated ever reaches `fetch` itself.
 */
import { HOST_CLIENT_CONFIG } from "@cove-extensions/ui-shared/extensionRequest";

import type { CreateClientConfig } from "../../wire/client.gen";

export const createClientConfig: CreateClientConfig = (config) => ({
  ...config,
  ...HOST_CLIENT_CONFIG,
});
