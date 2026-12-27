/** Named by `runtimeConfigPath` in the wire generator, and called once as the client is created. */
import { HOST_CLIENT_CONFIG } from "@cove-extensions/ui-shared/extensionRequest";

import type { CreateClientConfig } from "../../wire/client.gen";

export const createClientConfig: CreateClientConfig = (config) => ({
  ...config,
  ...HOST_CLIENT_CONFIG,
});
