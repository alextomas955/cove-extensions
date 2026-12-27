import { defineConfig } from "eslint/config";
import js from "@eslint/js";
import globals from "globals";
import tseslint from "typescript-eslint";
import reactHooks from "eslint-plugin-react-hooks";
import prettier from "eslint-config-prettier";
import boundaries from "eslint-plugin-boundaries";
import { readCatalog } from "./scripts/repo-files.mjs";

// The single ESLint config for the whole monorepo - every extension's React/TS UI bundle and every
// first-party .mjs/.cjs helper/build/test script. There is intentionally no per-extension ESLint
// config: a new extension's src/ and scripts are linted here automatically by path, so the ruleset
// never drifts between extensions. Formatting is Prettier's job (the `prettier` config last disables
// every stylistic rule).

// Dead-code rules shared by every file type; `_`-prefixed names are the opt-out convention for
// deliberately-unused bindings.
const noUnusedVars = [
  "error",
  { argsIgnorePattern: "^_", varsIgnorePattern: "^_", caughtErrorsIgnorePattern: "^_" },
];

// e2e specs pass browser-context callbacks to page.evaluate(...), so those files legitimately name
// browser globals (document/window) alongside the Node globals every script uses.
const scriptGlobals = { ...globals.node, ...globals.browser };
const scriptRules = {
  ...js.configs.recommended.rules,
  "no-unused-vars": noUnusedVars,
  "no-duplicate-imports": "error",
  // Playwright fixtures use the empty-pattern `async ({}, use) => …` signature for a fixture with no
  // dependencies; that is required idiom, not a mistake.
  "no-empty-pattern": "off",
};

// The raw-HTML React prop, banned on both UI surfaces. Hoisted so its three selectors share one wording.
const noRawHtml =
  "Raw-HTML rendering is banned: filenames, diffs and flags must render as escaped text nodes, never as parsed HTML.";

// Classes that some Cove version the extensions support does not have in its stylesheet, such as an
// alpha border or fill that Cove's own source never uses. The element renders without the style, so set
// it inline from Cove's custom property. `bg-red-400/80` is another class, and Cove has it.
const absentClasses = [
  "focus-visible:ring-1",
  "focus-visible:ring-accent",
  "lg:top-4",
  "bg-amber-400/10",
  "border-amber-400/40",
  "bg-red-950/40",
  "bg-green-500/10",
  "border-green-500/40",
  "bg-red-400",
];
const absentClass = new RegExp(`(?<![\\w-])(?:${absentClasses.join("|")})(?![\\w/-])`);

// An arbitrary-value class, such as `w-[123px]`. Cove's Tailwind build reads only Cove's own source, so
// the class has no style unless Cove uses the same one. The names in the lookahead are those.
const arbitraryClass =
  /(?<![\w-])-?(?!(?:[a-z-]+:)*(?:text-\[1[01]px\]|min-h-\[(?:2\.375|1\.875)rem\]|shadow-\[0_12px_30px_-20px_rgba\(0,0,0,0\.7\)\])(?![\w-]))[a-z][a-z0-9:-]*-\[/;

const inAnyString = (pattern) => `Literal[value=${pattern}], TemplateElement[value.raw=${pattern}]`;

// Every catalog UI bundle's tsconfig, for the boundaries block's TypeScript resolver below. The list
// comes from the catalog, so an extension that gains a UI is classified without an edit here.
const uiTsconfigProjects = readCatalog(import.meta.dirname)
  .filter((entry) => entry.uiPath)
  .map((entry) => `${entry.uiPath}/tsconfig.json`);

export default defineConfig(
  {
    ignores: [
      // Generated from the committed wire document; a program input, not lint's subject.
      "**/src/wire/**",
      "**/node_modules/**",
      "**/dist/**",
      "**/bin/**",
      "**/obj/**",
      "**/artifacts/**",
      "website/**",
      // Gitignored planning scratch and agent worktrees, not shipped source.
      ".planning/**",
      ".gsd/**",
      ".claude/**",
      // The design-system sync tool and its output. Gitignored, but flat config reads no ignore
      // file, so the entry has to be repeated here.
      ".ds-sync/**",
      ".design-sync/**",
      "design/**",
    ],
  },

  // --- Node helper / build / test scripts (.mjs/.cjs) across the whole monorepo ---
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

  // --- Every extension's React/TS UI bundle and the shared UI package (type-aware) ---
  {
    files: ["extensions/*/src/**/*.{ts,tsx}", "shared/ui-shared/**/*.{ts,tsx}"],
    extends: [tseslint.configs.strictTypeChecked, tseslint.configs.stylisticTypeChecked],
    languageOptions: {
      ecmaVersion: 2024,
      globals: { ...globals.browser },
      parserOptions: {
        projectService: true, // type-aware; finds each package's tsconfig automatically
        tsconfigRootDir: import.meta.dirname,
      },
    },
    plugins: {
      "react-hooks": reactHooks,
    },
    rules: {
      ...reactHooks.configs["recommended-latest"].rules,
      "@typescript-eslint/no-unused-vars": noUnusedVars,
      // The UIs deliberately build strings from template tokens like `$title`; allow numbers/booleans
      // in template expressions rather than forcing String(...) everywhere.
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

  // --- Import enforcement (both UI surfaces: extensions + the shared package) ---
  // Named exports only, no internal barrels.
  {
    files: ["extensions/*/src/**/*.{ts,tsx}", "shared/ui-shared/**/*.{ts,tsx}"],
    rules: {
      // Named exports only, so every import follows one uniform, greppable pattern. Each extension
      // entry and each vite config legitimately default-exports (the bundle entry object / Vite's
      // config contract) and is exempted in the override block below.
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
      // One import statement per module, with a separate `import type` allowed beside it.
      "no-duplicate-imports": ["error", { allowSeparateTypeImports: true }],
      // No internal barrels: import the concrete module, not an index re-export. The pattern matches
      // only index-file names - deliberately not ".", "./", ".." (a group containing those degenerates
      // via minimatch into match-everything, 127 false positives). The package
      // name `@cove-extensions/ui-shared` is unaffected - that specifier does not end in `index`, and
      // its src/index.ts is the one sanctioned barrel (the package's public entry).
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

  // The only files that may default-export: each extension's entry (the object the host loader reads)
  // and each Vite or Vitest config, which must. Everything else is named-export-only above.
  {
    files: [
      "extensions/*/src/**/index.ts",
      "extensions/*/src/**/vite.config.ts",
      "shared/ui-shared/vitest.config.ts",
    ],
    rules: { "no-restricted-exports": "off" },
  },

  // --- The bans on raw HTML and on classes without a style (both UI surfaces) ---
  {
    files: ["extensions/*/src/**/*.{ts,tsx}", "shared/ui-shared/**/*.{ts,tsx}"],
    rules: {
      // The three selectors are the three ways the prop can reach React - a JSX attribute, and an
      // object property under either an identifier or a string-literal key. The last two cover the
      // spread form (`<div {...{ dangerouslySetInnerHTML: … }} />`) and createElement props, which a
      // JSX-attribute-only check walks straight past.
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

  // --- Pure-logic modules: relative imports only ---
  // These modules are the L0 tier - pure and testable with no environment. Nothing here may reach for
  // react, the SDK, the shared barrel, or a node: builtin; a logic module needing one of those is doing
  // I/O and belongs in an INFRA or FEAT module.
  //
  // The no-internal-barrels group is restated rather than inherited: a later `no-restricted-imports`
  // entry replaces the earlier one for a matching file, so omitting it would switch the barrels ban off
  // for exactly the modules this block covers. It still bites after the `^[^.]` regex, which stops only
  // non-relative specifiers - the relative barrel hop (`./foo/index`) is the group's half.
  {
    files: [
      "extensions/*/src/**/*Logic.ts",
      "shared/ui-shared/**/*Logic.ts",
      // Pure modules whose names predate the *Logic.ts suffix.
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

  // --- Architectural boundaries (eslint-plugin-boundaries v7, `boundaries/dependencies`) ---
  // Encodes the slice isolation over both UIs: each feature slice folder is an element, its
  // sibling slices are off-limits (route through common/ or the entry), and common/ is importable by
  // any slice. The src-root index.ts (each extension's bundle entry, the one legitimate
  // barrel) is intentionally left unclassified - the rule does not constrain an unknown source, which
  // is exactly the entry's role: it may import any slice. The TS resolver follows
  // `@cove-extensions/ui-shared` to its source, so shared imports land as the `shared` element, not an
  // unclassified external. Authored against the v7 `policies`/object-
  // selector syntax (not the deprecated `element-types`/`rules` shape). A cross-slice import is an
  // error, not a warning.
  {
    files: ["extensions/*/src/**/*.{ts,tsx}", "shared/ui-shared/**/*.{ts,tsx}"],
    plugins: { boundaries },
    settings: {
      "import/resolver": {
        typescript: { noWarnOnMultipleProjects: true, project: uiTsconfigProjects },
      },
      "boundaries/elements": [
        // common/ is one element (incl. its ui/ and lib/); stopMatching keeps the broader slice glob
        // below from re-classifying it as a slice named "common".
        {
          type: "common",
          pattern: "extensions/*/src/*.Ui/src/common",
          capture: ["extension", "ui"],
          stopMatching: true,
        },
        // Generated from the extension's own committed OpenAPI document: type-only, importing
        // nothing. Every layer may depend downward onto it, so the broader slice glob below must not
        // classify it as a sibling.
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
          // External npm packages (react, @tanstack/react-query, …) are governed by boundaries/external,
          // not this rule; only import between local elements is constrained here.
          default: "disallow",
          policies: [
            {
              from: { element: { type: "common" } },
              allow: { to: { element: { types: { anyOf: ["common", "shared", "wire"] } } } },
            },
            // A feature slice may reach common/, the shared package and wire, but not a sibling slice.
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

  // must be last: disable all formatting rules so Prettier is the sole formatter.
  prettier,
);
