import path from "node:path";
import { defineConfig } from "vitest/config";
// By path: Node would load the package's TypeScript itself, and its JSON import has no import
// attribute.
import {
  createExtensionViteConfig,
  uiTestOptions,
} from "../../../../shared/ui-shared/vite/createExtensionViteConfig";

export default defineConfig({
  ...createExtensionViteConfig({ packageDir: __dirname }),
  test: {
    ...uiTestOptions,
    setupFiles: ["src/testSetupFile.ts"],
    alias: {
      ...uiTestOptions.alias,
      "@cove/runtime/api": path.resolve(__dirname, "src/common/lib/testHost.ts"),
    },
  },
});
