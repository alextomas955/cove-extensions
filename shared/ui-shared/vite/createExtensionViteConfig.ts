import path from "node:path";
import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import type { ViteUserConfig } from "vitest/config";

// Every npm module that Cove serves, and the name that the bundle imports it by. The source keeps the
// npm names, because the JSX compiler and the libraries we bundle import React by them too. A module
// missing from this map is bundled with no warning, and a second React breaks hooks.
const HOST_MODULES = {
  react: "@cove/runtime/react",
  "react-dom": "@cove/runtime/react-dom",
  "react-dom/client": "@cove/runtime/react-dom-client",
  "react/jsx-runtime": "@cove/runtime/react-jsx-runtime",
  "react/jsx-dev-runtime": "@cove/runtime/react-jsx-dev-runtime",
  "@tanstack/react-query": "@cove/runtime/react-query",
  "lucide-react": "@cove/runtime/lucide-react",
};

const factoryDir = path.dirname(fileURLToPath(import.meta.url));

export const uiTestOptions = {
  include: ["src/**/*.test.{ts,tsx}"],
  environment: "node",
  // Here and not in `resolve.alias`: the build reads that too, and would bundle a stand-in.
  alias: {
    "@cove/runtime/components": path.resolve(factoryDir, "../src/coveRuntimeComponentsStub.tsx"),
  },
  coverage: {
    provider: "v8",
    // `lcov` would also write an HTML tree, which the scanner then indexes as source. The scanner
    // reads the paths from the repository root.
    reporter: ["text-summary", ["lcovonly", { projectRoot: path.resolve(factoryDir, "../../..") }]],
    include: ["src/**/*.{ts,tsx}"],
    exclude: [
      "**/src/wire/**",
      "**/*.test.ts",
      "**/*.test.tsx",
      // The helpers of the tests.
      "**/src/**/test[A-Z]*.{ts,tsx}",
    ],
  },
} satisfies ViteUserConfig["test"];

export function createExtensionViteConfig({ packageDir }: { packageDir: string }): ViteUserConfig {
  return {
    plugins: [
      react(),
      {
        name: "extension-production-env",
        // Build only: in a test run this loads React's production build, which has no `act`.
        apply: "build",
        config: () => ({
          // A browser has no `process`.
          define: { "process.env.NODE_ENV": JSON.stringify("production") },
        }),
      },
    ],
    build: {
      lib: {
        entry: path.resolve(packageDir, "src/index.ts"),
        formats: ["es"],
        fileName: () => "index.mjs",
      },
      rolldownOptions: {
        external: [...Object.keys(HOST_MODULES), /^@cove\/runtime\//],
        output: { paths: HOST_MODULES },
      },
      // An extension ships no stylesheet, because one would apply to every Cove page.
      cssCodeSplit: false,
    },
    test: {
      ...uiTestOptions,
      setupFiles: ["src/testSetupFile.ts"],
      alias: {
        ...uiTestOptions.alias,
        "@cove/runtime/api": path.resolve(packageDir, "src/common/lib/testHost.ts"),
      },
    },
  };
}
