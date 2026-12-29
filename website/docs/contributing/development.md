---
sidebar_position: 2
---

# Development

What to run after an edit, where to run it, and what a failure means. If you have no working build yet,
start with [Get a first build](./getting-started).

**Check the directory before you run an npm script.** The same script name does different things in
different directories. See [Configuration reference](./configuration#more-than-one-packagejson).

## Build and check the C# side

From the repo root, build every project:

```sh
dotnet build CoveExtensions.slnx
```

Or build one extension:

```sh
dotnet build extensions/Renamer/src/Renamer/Renamer.csproj
```

Warnings are errors, so an analyzer finding or an unused private member fails the build. A NuGet security
notice does not. See [Compiler and analyzer settings](./configuration#compiler-and-analyzer-settings).

Read the `Cove:` line in the output to see which Cove the build used. `dotnet test` does not print it.
See [Check which source was selected](./configuration#check-which-source-was-selected).

Then run the tests. See [Testing](./testing).

## Build and check an extension's UI

From the UI directory, such as `extensions/Renamer/src/Renamer.Ui/`:

```sh
npm run typecheck   # generates the wire and host types, then runs tsc
npm run test        # generates the wire types, then runs Vitest once
npm run verify      # typecheck, host import check, tests
npm run build       # writes dist/index.mjs
```

Run `verify` before you push. CI's `ui-verify` job runs the same command. Do not commit `dist/`. CI
builds the bundle from source.

- **`typecheck` needs a Cove checkout** with its `ui/` packages installed. Cove publishes no types for
  the `@cove/runtime/*` modules, so `generate-host-types.mjs` makes them from the checkout, in
  `.host-types/`.
- **`check-host-imports` fails on a name that Cove's copy of a library does not export.** Such an import
  compiles, but the whole bundle then fails to load in the browser. Without a `../cove` checkout the
  check prints that it skipped, and passes.

## Regenerate the wire types after a handler change

Do these in order when you change an endpoint's shape.

1. Rewrite the committed `wire/openapi.json`, from the repo root:

   ```sh
   COVE_WIRE_DOC_UPDATE=1 dotnet test --project extensions/Renamer/src/Renamer.Tests/Renamer.Tests.csproj --filter-class "*OpenApiDocumentTests"
   ```

   In PowerShell, set `$env:COVE_WIRE_DOC_UPDATE = "1"` first and remove it afterwards.

2. Generate the types, for every extension or for one:

   ```sh
   npm run generate:wire
   node scripts/generate-wire-types.mjs --extension com.alextomas955.renamer
   ```

3. Run `npm run typecheck` in the UI directory. It shows each field that changed.

If you skip step 1, the test fails because the document differs. If you skip step 2, the UI compiles
against old types, and a field the server no longer sends is `undefined` in the browser.

## Deploy into a local Cove host

From the repo root, with the extension's name as `extensions/catalog.json` spells it:

```sh
node scripts/deploy-dev.mjs Renamer
```

The script builds the extension against your Cove checkout, builds the UI, assembles the files a release
ships, and installs them in Cove's data directory. Restart Cove afterwards, because it loads an
extension only at startup.

- Run `npm ci` first if the extension has a UI.
- The script replaces everything in the extension's folder under `extensions/` in that data directory.
- On macOS and Linux, set `COVE_HOME` to the data directory. The script stops without it.

## Format and lint

### TypeScript, Markdown, JSON and YAML

From the repo root:

```sh
npm run format        # Prettier, writes
npm run format:check  # Prettier, checks
npm run lint          # ESLint
npm run lint:fix      # ESLint, fixes what it can
npm run lint:md       # Markdown rules; pass no path
```

ESLint reads types. Before `npm run lint`, run these from the repo root:

```sh
npm ci
npm run generate:wire
node scripts/generate-host-types.mjs
```

Without the host types some rules do not run, and lint still passes. CI then fails on what you did not
see.

Cove's Tailwind build does not read your bundle, so a class that Cove itself does not use has no effect in
the browser. This check finds such a class:

```sh
npm run check:host-classes
```

- It compares the UI sources with the highest `minCoveVersion` of the extensions. A UI with a lower one can
  use a class that only the newer Cove has, and the check then passes.
- It reads that version from its git tag, so the checkout can be on a newer commit. If the tag is missing,
  run `git fetch --tags` in the checkout.
- It uses Cove's own Tailwind, so run `npm ci` in the checkout's `ui/` first.
- It reports only names that have the form of a Tailwind class. A misspelled name such as `flxe` is not
  reported. A wrong color such as `text-unknown` is reported in a `className`. In another string it is
  reported only when each word can be a class and Cove uses at least one of them.

### C# formatting

From the repo root:

```sh
npm run format:cs        # writes
npm run format:cs:check  # checks
```

Use the script, not `dotnet format`. With a `../cove` checkout, `dotnet format` also checks Cove's
source and reports hundreds of findings. The script excludes that folder.

If you do pass a folder to `--include` or `--exclude`, end it with `/`. Without the slash it matches
nothing and exits 0.

## Run the merge checks

Each of these runs on every pull request. Run the ones your change can break. Run all of them after a
change to the root tooling.

| Check              | What it catches                                                             | Command                                                                | Directory          |
| ------------------ | --------------------------------------------------------------------------- | ---------------------------------------------------------------------- | ------------------ |
| Prettier           | Formatting, including these pages                                           | `npm run format:check`                                                 | repo root          |
| ESLint             | Lint errors and imports between sibling features                            | `npm run lint`                                                         | repo root          |
| Host classes       | A Tailwind class that Cove has no style for                                 | `npm run check:host-classes`                                           | repo root          |
| C# formatting      | `.editorconfig` violations                                                  | `npm run format:cs:check`                                              | repo root          |
| C# analyzers       | Any compiler or analyzer warning                                            | `dotnet build CoveExtensions.slnx -c Release -p:CoveSourceMode=source` | repo root          |
| syncpack           | One dependency at different versions                                        | `npm run syncpack`                                                     | repo root          |
| knip               | Dead files, unused exports and unused dependencies                          | `npm run knip`                                                         | repo root          |
| markdownlint       | Markdown rule violations                                                    | `npm run lint:md`                                                      | repo root          |
| Catalog validator  | A missing file, a project not in the solution, a wrong minimum Cove version | `node scripts/validate-extension-repo.mjs`                             | repo root          |
| Docs site          | A broken link or import, and a type error in the site                       | `npm ci && npm run typecheck && npm run build`                         | `website`          |
| Repo tooling tests | A broken script in `scripts/`                                               | `npm test`                                                             | repo root          |
| UI verify          | Types, host imports and unit tests of one UI                                | `npm run verify`                                                       | the UI             |
| Shared UI verify   | Types and unit tests of the shared UI package                               | `npm run verify`                                                       | `shared/ui-shared` |

- C# analyzers, the host class check and both UI checks stop without a Cove checkout. The host import check
  skips without one, and passes.
- The host import check also needs `npm run generate:extension-runtime`, run once in the checkout's
  `ui/`.
- knip needs the wire types.

### What blocks a merge

Only a check that a CI workflow runs can block a merge. Every check in the table runs in
`.github/workflows/ci.yml`. The jobs whose checks need Cove also check it out. The C# analyzers have no job
of their own. They run when the test jobs build the projects.

- That workflow ends in one `required-checks` job, which fails unless every other job passed. A new job
  blocks a merge only when it is in that job's `needs`.
- The C# and JavaScript results of `.github/workflows/codeql.yml` block a merge too. Its result for the
  workflow files does not.
- Which checks GitHub requires is a repository setting for `main`, not a file.

`.github/workflows/docs.yml` publishes the docs site after a merge. See
[Writing docs](./writing-docs).

## The pre-commit hook

`lefthook.yml` runs on each commit: Prettier and ESLint on staged files, the host import
check, and `dotnet format` on staged C# files. Prettier, ESLint and
`dotnet format` fix the files and stage them again. The hook runs no build and no tests.

`npm ci` at the root installs the hook. If npm blocks install scripts, the hook is missing or cannot
run, and the commit still succeeds. Check it:

```sh
npx lefthook version
```

It must print a version, and `.git/hooks/pre-commit` must exist. If not, run `npm install` at the root
and approve the lefthook install script.

Anyone can skip a hook, so a successful commit does not prove that the checks ran.

## Known traps

- **The UI typecheck fails on a missing module, or ESLint or knip reports errors in files you did not
  touch.** The wire types are missing. A fresh clone and a new worktree both start without them. Run
  `npm ci` and `npm run generate:wire` at the repo root.
- **The UI typecheck stops with `generate-host-types: no Cove checkout`.** Add a checkout at `../cove`,
  or set `COVE_REPO`.
- **The UI typecheck stops with `has no installed TypeScript`.** Run `npm ci` in the checkout's `ui/`.
- **The UI typecheck cannot find the types for `react-dom`.** Run `npm ci` at the repo root.
- **`dotnet format` finds nothing in the test project, and says
  `Required references did not load for Renamer.Tests`.** Without a Cove checkout it checks only
  whitespace there, and passes. Add a checkout.
- **A commit completes and nothing was checked.** The hook is missing. See
  [The pre-commit hook](#the-pre-commit-hook).
- **A script does nothing, or not what you expected.** You are in the wrong directory.
