import path from "node:path";
import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import type { ViteUserConfig } from "vitest/config";

export interface ExtensionViteOptions {
  /** `__dirname` of the consuming `vite.config.ts` (anchors the lib entry). */
  packageDir: string;
  /** Lib entry relative to `packageDir`. Default `"src/index.ts"`. */
  entry?: string;
  /** Appended to the host-import-map externals below. */
  extraExternals?: string[];
}

// The host import-map provides these; a second React bundled here would break hook identity.
//
// Both spellings of every module the import map serves: the canonical `@cove/runtime/*` name and the
// bare alias where one exists. A specifier missing from the list is bundled rather than resolved
// against the host, and an external is a name match, so the build reports nothing. The set is
// therefore the host's whole import map, not the spellings this repo imports today.
//
// It sits in JSON so `scripts/check-host-externals.mjs` reads the same bytes this config does.
import HOST_EXTERNALS from "./host-externals.json";

const factoryDir = path.dirname(fileURLToPath(import.meta.url));

/** The Vitest options every UI package shares, this one included. */
export const uiTestOptions = {
  include: ["src/**/*.test.{ts,tsx}"],
  environment: "node",
  // Cove's import map serves these two and a bundle externalizes them, so a test resolves them to
  // stand-ins. Declared here rather than in `resolve.alias`, which the build reads too and where an
  // alias would bundle a stand-in into the shipped file.
  alias: {
    "@cove/runtime/api": path.resolve(factoryDir, "../src/coveRuntimeApiStub.ts"),
    "@cove/runtime/components": path.resolve(factoryDir, "../src/coveRuntimeComponentsStub.tsx"),
  },
  coverage: {
    provider: "v8",
    // lcovonly writes the report alone; the lcov reporter also emits an HTML tree, which a scanner
    // pointed at this directory then indexes as source. The scanner resolves each recorded path
    // against the repository root.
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

/**
 * The Vite library-mode config every extension UI bundle shares: React plugin, the host import-map
 * externals, the `index.mjs` output the manifest's `jsBundle` points at, and the test options.
 */
export function createExtensionViteConfig(options: ExtensionViteOptions): ViteUserConfig {
  const { packageDir, entry = "src/index.ts", extraExternals = [] } = options;

  return {
    plugins: [
      react(),
      {
        name: "extension-production-env",
        // Build only. Applied in every mode it also reaches the test run, where it hands vitest
        // React's production build: that build ships no `act`, so a suite can flush a render only by
        // waiting a fixed span, and a slow enough runner then reads a render that has not committed.
        apply: "build",
        config: () => ({
          // Library bundles run in the browser, where `process` is unavailable.
          define: { "process.env.NODE_ENV": JSON.stringify("production") },
        }),
      },
    ],
    build: {
      lib: {
        entry: path.resolve(packageDir, entry),
        formats: ["es"],
        fileName: () => "index.mjs",
      },
      rolldownOptions: {
        external: [...HOST_EXTERNALS, ...extraExternals],
      },
      // The panel styles via the host's already-emitted Tailwind utilities; it ships no stylesheet.
      cssCodeSplit: false,
    },
    test: uiTestOptions,
  };
}
