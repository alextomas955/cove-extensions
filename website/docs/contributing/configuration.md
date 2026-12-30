---
sidebar_position: 7
---

# Configuration reference

The settings of the build and the tooling, grouped by the file that holds them. Read the current value
from that file. This page says only what each setting does.

## The .NET SDK pin

`global.json` at the repo root pins the SDK and selects the test runner.

| Key               | What it does                                                | Valid values                                                                                                   |
| ----------------- | ----------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------- |
| `sdk.version`     | The .NET SDK version that every `dotnet` command uses.      | Any SDK version.                                                                                               |
| `sdk.rollForward` | How much newer than `sdk.version` the installed SDK can be. | `disable`, `patch`, `feature`, `minor`, `major`, `latestPatch`, `latestFeature`, `latestMinor`, `latestMajor`. |
| `test.runner`     | The test host that `dotnet test` uses.                      | `VSTest` or `Microsoft.Testing.Platform`.                                                                      |

With `Microsoft.Testing.Platform`, name a project with `dotnet test --project <path>`.

## Cove source selection

An extension builds against a local Cove checkout or against the published NuGet packages.
`Directory.Build.props` chooses, and `Directory.Build.targets` stops the build when it cannot do what
was chosen.

| Setting          | How to set it                               | What it does                                                                                                                                               |
| ---------------- | ------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `CoveSourceMode` | `-p:CoveSourceMode=…` or `COVE_SOURCE_MODE` | Forces the choice: `source` or `none`. Any other value is a build error.                                                                                   |
| `CoveRepoRoot`   | `-p:CoveRepoRoot=…` or `COVE_REPO`          | The root of a Cove checkout, which holds `src/Cove.Data/Cove.Data.csproj`. Setting it selects `source`. A relative path starts from the root of this repo. |

### Precedence

Highest first:

1. `CoveSourceMode`.
2. `CoveRepoRoot`, which selects `source`.
3. A checkout at `../cove`, which selects `source`.
4. Otherwise `none`, the NuGet packages.

If you ask for `source` and there is no checkout, the build stops. It does not use the packages
instead. If you ask for nothing and the checkout is not at `../cove`, the build uses the packages.

### Check which source was selected

`dotnet build` prints one line that starts with `Cove:`. It has the mode, and the full path of the
checkout or the package version. `dotnet test` does not print it.

To check without a build:

```sh
dotnet msbuild extensions/Renamer/src/Renamer/Renamer.csproj \
  -getProperty:CoveSourceMode \
  -getProperty:CoveRepoRootResolved
```

`CoveSourceMode` is `source` when the build uses the checkout. Name a `.csproj`. The
same query on `CoveExtensions.slnx` fails with `MSB1063`.

### The minimum Cove version

| Property         | What it does                                                                                                                          |
| ---------------- | ------------------------------------------------------------------------------------------------------------------------------------- |
| `CoveMinVersion` | The lowest `minCoveVersion` an extension here can declare. A project without an `extension.json` builds against this version.         |
| `CoveSdkVersion` | The version of the Cove packages a project builds against. It comes from `minCoveVersion` in the `extension.json` beside the project. |

Both are in `Directory.Build.props`. Each extension builds against the version it declares, so raising
one extension's minimum leaves the others alone.

Raise `minCoveVersion` only when the extension needs something from that Cove version. Users below it
cannot install the extension. Never change it to make a version check pass.

### The Cove test image

`CoveTestImageRepository` in `Directory.Build.props` names the Cove container image that the end-to-end
tests use. No property sets the tag. CI works out the tags from each extension's `minCoveVersion`. A
local run uses `COVE_E2E_TAG`, or the highest `minCoveVersion` of the extensions.

### Compiler and analyzer settings

These are in `Directory.Build.props` and apply to every project.

| Property                    | What it does                                                                                           |
| --------------------------- | ------------------------------------------------------------------------------------------------------ |
| `TargetFramework`           | The one target framework.                                                                              |
| `TreatWarningsAsErrors`     | Any compiler or analyzer warning fails the build.                                                      |
| `WarningsNotAsErrors`       | Keeps NuGet's security notices, `NU1901` to `NU1904`, as warnings.                                     |
| `AnalysisLevel`             | The .NET analyzer rule set. The analyzers are part of the SDK, so do not add the NetAnalyzers package. |
| `EnforceCodeStyleInBuild`   | Runs the `IDE` style rules in a command-line build.                                                    |
| `GenerateDocumentationFile` | On, so that `IDE0005` reports an unused `using`.                                                       |
| `NoWarn`                    | Turns off `CS1591` and `CS1573`, which ask for a doc comment on every public member and parameter.     |
| `EnableDynamicLoading`      | Required, because Cove loads every extension at runtime.                                               |

A new advisory in a package does not fail the build, also when the package is an indirect one. Only the
build output reports it. Dependabot raises no alert for a NuGet package here, because GitHub's dependency
graph reads neither the versions in `Directory.Packages.props` nor the indirect packages. To list the
affected packages, run this from the repo root:

```sh
dotnet list CoveExtensions.slnx package --vulnerable --include-transitive
```

The same file has the settings and packages of every test project. It applies them to a project whose
name ends in `.Tests`, so a new one needs only its project references.

`Directory.Build.targets` adds the Sonar C# analyzer to every project. The pre-commit hook checks only
the files you staged, so a clean commit does not mean a clean solution.

## Package versions

Add a NuGet version to `Directory.Packages.props`, and leave the version out of the `.csproj`. Read the
comment on an entry before you change it. Some versions are held back for a reason.

`Cove.Sdk` is the exception. It uses `$(CoveSdkVersion)`, so Dependabot does not raise it.

## Node packages and scripts

### More than one `package.json`

- the repo root: the shared tooling
- `website/`: the docs site
- `tests/e2e/`: the end-to-end harness
- `extensions/*/e2e/`: each extension's suite
- each extension's UI project, such as `extensions/Renamer/src/Renamer.Ui/`
- `shared/ui-shared/`: the shared UI code

`npm run <script>` uses the nearest `package.json`, so **the same script name does different things in
different directories**:

| Script          | At the repo root               | In a UI project                                      | Elsewhere                                                                                                |
| --------------- | ------------------------------ | ---------------------------------------------------- | -------------------------------------------------------------------------------------------------------- |
| `test`          | Tests `scripts/`.              | Generates the wire types, then runs Vitest.          | `tests/e2e/` runs Playwright. `extensions/*/e2e/` runs that suite only. `shared/ui-shared/` runs Vitest. |
| `generate:wire` | Generates for every extension. | Generates for that extension.                        | -                                                                                                        |
| `build`         | Not defined.                   | Generates the wire types, then builds the UI bundle. | `website/` builds the docs site.                                                                         |

### Installs

Every directory in the list is an npm workspace except `website/`. Run `npm ci` once at the repo root.
It installs all the workspaces from one lockfile, into the root `node_modules/`.

`website/` has its own lockfile, so run `npm ci` there too before you work on the site.

### The root `package.json`

| Field             | What it does                                                                                |
| ----------------- | ------------------------------------------------------------------------------------------- |
| `engines.node`    | The minimum Node version. `website/package.json` has its own.                               |
| `volta.node`      | The exact Node version. CI and Volta use it, and each UI project points to it.              |
| `workspaces`      | The directories npm treats as workspaces.                                                   |
| `overrides`       | Forces the version of an indirect dependency.                                               |
| `devDependencies` | The shared tooling: formatter, linter, dead-code check, hook runner, wire generator.        |
| `prepare`         | Installs the pre-commit hook. See [The pre-commit hook](./development#the-pre-commit-hook). |

## Style and check configuration

No extension has a copy of these files. A new extension adds its projects to `CoveExtensions.slnx`. The
other files need no edit.

| File                          | What it controls                                                               |
| ----------------------------- | ------------------------------------------------------------------------------ |
| `.editorconfig`               | Encoding, line endings, indentation, and the C# style and analyzer severities. |
| `.prettierrc.json`            | Prettier's options.                                                            |
| `.prettierignore`             | What Prettier skips.                                                           |
| `eslint.config.mjs`           | ESLint for every UI and every `.mjs` script.                                   |
| `.knip.json`                  | Dead files, unused exports and unused dependencies in TypeScript and scripts.  |
| `.syncpackrc.json`            | Different versions of one dependency across the `package.json` files.          |
| `.markdownlint-cli2.jsonc`    | The Markdown rules and the files they apply to.                                |
| `lefthook.yml`                | The pre-commit checks.                                                         |
| `CoveExtensions.slnx`         | The projects that a build of the whole repo and the C# format check read.      |
| `.github/workflows/sonar.yml` | SonarQube Cloud analysis and coverage import. It does not block a merge.       |

Before you edit one of them:

- **`.editorconfig`** makes `IDE0051`, `IDE0052` and `IDE0060` errors, so an unused private member or
  parameter fails the build.
- **`.prettierignore`** repeats the entries of nested `.gitignore` files that name files Prettier can format,
  because Prettier reads only the `.gitignore` in its working directory. It also skips lockfiles and `wire/openapi.json`. A test compares the exact
  text of that document.
- **`eslint.config.mjs`** finds each UI through `extensions/catalog.json`. It skips the generated wire
  types and `website/`.
- **`.knip.json`** names the entry files that knip does not find by itself. An ignore entry that hides one
  finding also hides later findings of that kind.
- **`.syncpackrc.json`** lists its files in `source`, and leaves out `website/`, which shares no code
  with the extensions. The ignored group has its reason in `label`.
- **`.markdownlint-cli2.jsonc`** has the file list. A path on the command line adds to that list and
  does not replace it.

## The extension registry

`extensions/catalog.json` lists the extensions and what CI does with each one. See
[The catalog is the registry](./architecture#the-catalog-is-the-registry).

## Environment variables

| Variable                  | What it does                                                                                                                             | Read by                                                                                                                                                  |
| ------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `COVE_REPO`               | The root of a Cove checkout. Selects `source` and wins over `../cove`.                                                                   | `Directory.Build.props`, `scripts/check-host-classes.mjs`, `scripts/check-host-imports.mjs`, `scripts/generate-host-types.mjs`, `scripts/deploy-dev.mjs` |
| `COVE_SOURCE_MODE`        | Forces `source` or `none`.                                                                                                               | `Directory.Build.props`                                                                                                                                  |
| `COVE_HOME`               | The Cove data directory to deploy into. Required on macOS and Linux.                                                                     | `scripts/deploy-dev.mjs`                                                                                                                                 |
| `COVE_E2E_IMAGE`          | The full image name for the end-to-end Cove. Wins over the repository and the tag.                                                       | `tests/e2e/lib/harness.mjs`                                                                                                                              |
| `COVE_E2E_TAG`            | The tag of the end-to-end Cove image.                                                                                                    | `tests/e2e/lib/harness.mjs`                                                                                                                              |
| `COVE_E2E_NETWORK`        | The base name of the Docker networks that the end-to-end suite creates.                                                                  | `tests/e2e/lib/global-setup.mjs`                                                                                                                         |
| `COVE_WIRE_DOC_UPDATE`    | Set to `1` to make the wire-document test write the document instead of comparing it.                                                    | `shared/Cove.Extensions.Shared.Testing/ExtensionOpenApiDocumentTests.cs`                                                                                 |
| `COVE_TEST_SECOND_VOLUME` | A folder on another filesystem, for the tests that move a file across drives. They fail when the folder is missing or on the same drive. | `extensions/Renamer/src/Renamer.Tests/TestSupport/SecondVolume.cs`                                                                                       |
| `THEPORNDB_API_KEY`       | A ThePornDB key. Runs the live test of its catalogue, which is skipped without one.                                                      | `extensions/WhisparrSync/src/WhisparrSync.Tests/Providers/ProviderCountTests.cs`                                                                         |
| `CI`                      | In the end-to-end suite: a longer startup limit, fewer workers, retries, and no `test.only`.                                             | `tests/e2e/playwright.config.mjs`, `tests/e2e/lib/harness.mjs`, `extensions/WhisparrSync/e2e/lib/whisparr-fixture.mjs`                                   |
