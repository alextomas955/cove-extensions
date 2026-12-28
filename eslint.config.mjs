import { defineConfig } from "eslint/config";
import js from "@eslint/js";
import globals from "globals";
import tseslint from "typescript-eslint";
import reactHooks from "eslint-plugin-react-hooks";
import prettier from "eslint-config-prettier";
import boundaries from "eslint-plugin-boundaries";
import { readCatalog } from "./scripts/repo-files.mjs";

// The one ESLint config of this repository. It finds each extension's UI and scripts by path, so no
// extension has a config of its own.

const noUnusedVars = [
  "error",
  { argsIgnorePattern: "^_", varsIgnorePattern: "^_", caughtErrorsIgnorePattern: "^_" },
];

// A callback passed to `page.evaluate` runs in the browser.
const scriptGlobals = { ...globals.node, ...globals.browser };
const scriptRules = {
  ...js.configs.recommended.rules,
  "no-unused-vars": noUnusedVars,
  "no-duplicate-imports": "error",
  // `async ({}, use) => …` is how Playwright spells a fixture with no dependencies.
  "no-empty-pattern": "off",
};

const noRawHtml =
  "Raw-HTML rendering is banned: filenames, diffs and flags must render as escaped text nodes, never as parsed HTML.";

// Classes that Cove's stylesheet lacks, so that an element had no style. Set the style inline
// from Cove's custom property. `bg-red-400/80` is another class, and Cove has it.
const absentClasses = ["lg:top-4", "bg-red-400"];
const absentClass = new RegExp(String.raw`(?<![\w-])(?:${absentClasses.join("|")})(?![\w/-])`);

// Cove's Tailwind build reads only Cove's own source, so an arbitrary-value class such as
// `w-[123px]` has no style unless Cove uses the same one. These are the ones it uses.
const hostArbitraryClasses = [
  String.raw`text-\[1[01]px\]`,
  String.raw`min-h-\[(?:2\.375|1\.875)rem\]`,
  String.raw`shadow-\[0_12px_30px_-20px_rgba\(0,0,0,0\.7\)\]`,
];
const arbitraryClass = new RegExp(
  String.raw`(?<![\w-])-?(?!(?:[a-z-]+:)*(?:${hostArbitraryClasses.join("|")})(?![\w-]))[a-z][a-z0-9:-]*-\[`,
);

const inAnyString = (pattern) => `Literal[value=${pattern}], TemplateElement[value.raw=${pattern}]`;

const uiTsconfigProjects = readCatalog(import.meta.dirname)
  .filter((entry) => entry.uiPath)
  .map((entry) => `${entry.uiPath}/tsconfig.json`);

export default defineConfig(
  {
    ignores: [
      // Generated from the wire document.
      "**/src/wire/**",
      "**/node_modules/**",
      "**/dist/**",
      "**/bin/**",
      "**/obj/**",
      "**/artifacts/**",
      "website/**",
      // Gitignored. Flat config does not read `.gitignore`, so these are repeated here.
      ".planning/**",
      ".gsd/**",
      ".claude/**",
      ".ds-sync/**",
      ".design-sync/**",
      "design/**",
    ],
  },

  {
    files: ["**/*.mjs"],
    languageOptions: { ecmaVersion: "latest", sourceType: "module", globals: scriptGlobals },
    rules: scriptRules,
  },
  {
    files: ["**/*.cjs"],
    languageOptions: { ecmaVersion: "latest", sourceType: "commonjs", globals: scriptGlobals },
    rules: scriptRules,
  },

  {
    files: ["extensions/*/src/**/*.{ts,tsx}", "shared/ui-shared/**/*.{ts,tsx}"],
    extends: [tseslint.configs.strictTypeChecked, tseslint.configs.stylisticTypeChecked],
    languageOptions: {
      ecmaVersion: 2024,
      globals: { ...globals.browser },
      parserOptions: {
        projectService: true,
        tsconfigRootDir: import.meta.dirname,
      },
    },
    plugins: {
      "react-hooks": reactHooks,
    },
    rules: {
      ...reactHooks.configs["recommended-latest"].rules,
      "@typescript-eslint/no-unused-vars": noUnusedVars,
      // Allows a handler such as `onChange={(value) => set(value)}` on one line.
      "@typescript-eslint/no-confusing-void-expression": ["error", { ignoreArrowShorthand: true }],
      "@typescript-eslint/restrict-template-expressions": [
        "error",
        { allowNumber: true, allowBoolean: true },
      ],
    },
  },
  {
    files: ["extensions/*/src/**/*.test.{ts,tsx}", "shared/ui-shared/**/*.test.{ts,tsx}"],
    rules: { "@typescript-eslint/no-non-null-assertion": "off" },
  },

  {
    files: ["extensions/*/src/**/*.{ts,tsx}", "shared/ui-shared/**/*.{ts,tsx}"],
    rules: {
      "no-restricted-exports": [
        "error",
        {
          restrictDefaultExports: {
            direct: true,
            named: true,
            defaultFrom: true,
            namedFrom: true,
            namespaceFrom: true,
          },
        },
      ],
      "no-duplicate-imports": ["error", { allowSeparateTypeImports: true }],
      // Index files only: a group with ".", "./" or ".." matches every import. The shared package's
      // `src/index.ts` is the one allowed barrel, and its specifier does not end in `index`.
      "no-restricted-imports": [
        "error",
        {
          patterns: [
            {
              group: ["**/index", "**/index.js", "**/index.ts", "**/index.mjs"],
              message: "No internal barrels: import the concrete module, not an index re-export.",
            },
          ],
        },
      ],
    },
  },

  // Cove's loader reads an extension's default export, and Vite and Vitest read a config's.
  {
    files: [
      "extensions/*/src/**/index.ts",
      "extensions/*/src/**/vite.config.ts",
      "shared/ui-shared/vitest.config.ts",
    ],
    rules: { "no-restricted-exports": "off" },
  },

  {
    files: ["extensions/*/src/**/*.{ts,tsx}", "shared/ui-shared/**/*.{ts,tsx}"],
    rules: {
      // The prop reaches React as a JSX attribute, or as an object property in a spread or in
      // `createElement` props.
      "no-restricted-syntax": [
        "error",
        {
          selector: 'JSXAttribute[name.name="dangerouslySetInnerHTML"]',
          message: noRawHtml,
        },
        {
          selector: 'Property[key.name="dangerouslySetInnerHTML"]',
          message: noRawHtml,
        },
        {
          selector: 'Property[key.value="dangerouslySetInnerHTML"]',
          message: noRawHtml,
        },
        {
          selector: inAnyString(absentClass),
          message:
            "A Cove version that the extensions support has no style for this class. Set the style inline from Cove's custom property.",
        },
        {
          selector: inAnyString(arbitraryClass),
          message:
            "Cove has no style for an arbitrary-value class that its own source does not use. Use a standard class, or an inline style.",
        },
      ],
    },
  },

  // A `*Logic.ts` module may import only relative paths, so its own code cannot use React, a
  // package or a `node:` builtin. A module that it imports still can, so this does not prove that a
  // test needs no environment.
  //
  // The barrel group is repeated, because this entry replaces the earlier `no-restricted-imports`
  // entry for these files.
  {
    files: [
      "extensions/*/src/**/*Logic.ts",
      "shared/ui-shared/**/*Logic.ts",
      // Under the same rule, with other names.
      "extensions/*/src/**/options.ts",
      "shared/ui-shared/**/actions.ts",
    ],
    rules: {
      "no-restricted-imports": [
        "error",
        {
          patterns: [
            {
              group: ["**/index", "**/index.js", "**/index.ts", "**/index.mjs"],
              message: "No internal barrels: import the concrete module, not an index re-export.",
            },
            {
              regex: "^[^.]",
              message:
                "A pure-logic module stays pure (L0): relative imports only - no react, no SDK, no shared barrel, no node: builtin. Move the I/O to an INFRA module and pass its result in.",
            },
          ],
        },
      ],
    },
  },

  // A feature folder may import `common/`, the shared package and the generated wire code, but no
  // other feature folder. A UI's own `src/index.ts` is not an element here, so it may import all of
  // them. The TypeScript resolver follows `@cove-extensions/ui-shared` to its source, so that
  // import counts as `shared`.
  {
    files: ["extensions/*/src/**/*.{ts,tsx}", "shared/ui-shared/**/*.{ts,tsx}"],
    plugins: { boundaries },
    settings: {
      "import/resolver": {
        typescript: { noWarnOnMultipleProjects: true, project: uiTsconfigProjects },
      },
      "boundaries/elements": [
        // `stopMatching` keeps the slice pattern below from also matching this folder and `wire`.
        {
          type: "common",
          pattern: "extensions/*/src/*.Ui/src/common",
          capture: ["extension", "ui"],
          stopMatching: true,
        },
        {
          type: "wire",
          pattern: "extensions/*/src/*.Ui/src/wire",
          capture: ["extension", "ui"],
          stopMatching: true,
        },
        {
          type: "slice",
          pattern: "extensions/*/src/*.Ui/src/*",
          capture: ["extension", "ui", "slice"],
        },
        { type: "shared", pattern: "shared/ui-shared/src" },
      ],
    },
    rules: {
      "boundaries/dependencies": [
        "error",
        {
          // This covers imports between these elements only, not npm packages.
          default: "disallow",
          policies: [
            {
              from: { element: { type: "common" } },
              allow: { to: { element: { types: { anyOf: ["common", "shared", "wire"] } } } },
            },
            {
              from: { element: { type: "slice" } },
              allow: { to: { element: { types: { anyOf: ["common", "shared", "wire"] } } } },
            },
            {
              from: { element: { type: "shared" } },
              allow: { to: { element: { type: "shared" } } },
            },
          ],
        },
      ],
    },
  },

  // Last, so that it turns off every formatting rule.
  prettier,
);
