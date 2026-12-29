import { defineConfig } from "vitest/config";
import { createExtensionViteConfig } from "../../../../shared/ui-shared/vite/createExtensionViteConfig";

export default defineConfig(createExtensionViteConfig({ packageDir: __dirname }));
