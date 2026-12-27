import path from "node:path";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vitest/config";
import { createExtensionViteConfig } from "../../../../shared/ui-shared/vite/createExtensionViteConfig";

// The shared UI package is consumed as raw source through a Vite alias rather than installed, so it
// has no node_modules and cannot host a runner of its own. Its suite runs from here as a second
// vitest project rooted at that package - one install, one runner, both surfaces.
const repoRoot = path.resolve(__dirname, "../../../..");
const sharedUiRoot = path.resolve(repoRoot, "shared/ui-shared");

const base = createExtensionViteConfig({ packageDir: __dirname, reactPlugin: react() });

// Cove's import map serves these, and a bundle externalizes them, so nothing resolves them in a test
// run: a component reaching one fails to transform rather than to render. Declared per test project
// rather than in `resolve.alias`, which the build reads too - an alias there would defeat the
// externals and bundle a stand-in into the shipped file.
const hostRuntimeStubs = {
  "@cove/runtime/api": path.resolve(sharedUiRoot, "src/coveRuntimeApiStub.ts"),
  "@cove/runtime/components": path.resolve(sharedUiRoot, "src/coveRuntimeComponentsStub.tsx"),
};

export default defineConfig({
  ...base,
  resolve: {
    ...base.resolve,
    // A bundle externalizes these, so nothing resolves them there. A test run has to, and the shared
    // package's source - including the JSX runtime the transform injects into it - would otherwise
    // resolve them against a node_modules that package does not have.
    dedupe: ["react", "react-dom", "lucide-react"],
  },
  test: {
    coverage: {
      provider: "v8",
      // lcovonly writes the report alone; the lcov reporter also emits an HTML tree, which a scanner
      // pointed at this directory then indexes as source. The scanner resolves each recorded path
      // against the repository root.
      reporter: ["text-summary", ["lcovonly", { projectRoot: repoRoot }]],
      // The shared package is a second project rooted outside this one. v8 records a file outside
      // the project root only with allowExternal, and matches it only against an absolute glob;
      // without both its files carry no record and a scanner reads that as nought per cent.
      allowExternal: true,
      include: ["src/**/*.{ts,tsx}", `${sharedUiRoot.replaceAll(path.sep, "/")}/src/**/*.{ts,tsx}`],
      exclude: ["**/src/wire/**", "**/*.test.ts", "**/*.test.tsx"],
    },
    projects: [
      {
        // Without `extends: true` an inline project inherits neither the react plugin nor the
        // `@cove-extensions/ui-shared` alias, and every test whose module graph reaches the shared
        // barrel fails to resolve.
        extends: true,
        test: {
          name: "renamer-ui",
          root: __dirname,
          include: ["src/**/*.test.{ts,tsx}"],
          environment: "node",
          alias: hostRuntimeStubs,
        },
      },
      {
        extends: true,
        test: {
          name: "ui-shared",
          root: sharedUiRoot,
          include: ["src/**/*.test.{ts,tsx}"],
          environment: "node",
          // The shared sources reach the host runtime exactly as the consuming bundle's own do, so
          // this project resolves it the same way. `dedupe` resolves from a project's root, which
          // here has no node_modules, so what a shared test renders is pinned to this package's
          // copies.
          alias: {
            ...hostRuntimeStubs,
            react: path.resolve(__dirname, "node_modules/react"),
            "react-dom": path.resolve(__dirname, "node_modules/react-dom"),
            "lucide-react": path.resolve(__dirname, "node_modules/lucide-react"),
            "@testing-library/react": path.resolve(
              __dirname,
              "node_modules/@testing-library/react",
            ),
            "@testing-library/user-event": path.resolve(
              __dirname,
              "node_modules/@testing-library/user-event",
            ),
          },
        },
      },
    ],
  },
});
