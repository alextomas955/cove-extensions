import { defineConfig } from "vitest/config";
// By path, not by package name: Node would load the package's TypeScript itself, and its JSON import
// has no import attribute.
import { createExtensionViteConfig } from "../../../../shared/ui-shared/vite/createExtensionViteConfig";

export default defineConfig(createExtensionViteConfig({ packageDir: __dirname }));
