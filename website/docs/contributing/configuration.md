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

| Setting              | How to set it                               | What it does                                                                                                                                               |
| -------------------- | ------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `CoveSourceMode`     | `-p:CoveSourceMode=…` or `COVE_SOURCE_MODE` | Forces the choice: `source` or `none`. Any other value is a build error.                                                                                   |
| `CoveRepoRoot`       | `-p:CoveRepoRoot=…` or `COVE_REPO`          | The root of a Cove checkout, which holds `src/Cove.Data/Cove.Data.csproj`. Setting it selects `source`. A relative path starts from the root of this repo. |
| `UseLocalCoveSource` | `-p:UseLocalCoveSource=true` or `false`     | An older way to set `CoveSourceMode`. It also reports the result.                                                                                          |

### Precedence

Highest first:

1. `CoveSourceMode`, then `UseLocalCoveSource`.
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
  -getProperty:UseLocalCoveSource \
  -getProperty:CoveRepoRootResolved
```

Read `UseLocalCoveSource`, not the setting you changed. It is `true` when the build uses the checkout.
Name a `.csproj`. The same query on `CoveExtensions.slnx` fails with `MSB1063`.

### The minimum Cove version

| Property         | What it does                                                                                                                          |
| ---------------- | ------------------------------------------------------------------------------------------------------------------------------------- |
| `CoveMinVersion` | The lowest `minCoveVersion` an extension here can declare. A project without an `extension.json` builds against this version.         |
| `CoveSdkVersion` | The version of the Cove packages a project builds against. It comes from `minCoveVersion` in the `extension.json` beside the project. |

Both are in `Directory.Build.props`. Each extension builds against the version it declares, so raising
one extension's minimum leaves the others alone.

Raise `minCoveVersion` only when the extension needs something from that Cove version. Users below it
cannot load the extension. Never change it to make a version check pass.

### The Cove test image

`CoveTestImageRepository` in `Directory.Build.props` names the Cove container image that the end-to-end
tests use. No property sets the tag. CI works out the tags from each extension's `minCoveVersion`. A
local run uses `COVE_E2E_TAG`, or the highest `minCoveVersion` of the extensions with a suite.

### Compiler and analyzer settings

These are in `Directory.Build.props` and apply to every project.

| Property                    | What it does                                                                                           |
| --------------------------- | ------------------------------------------------------------------------------------------------------ |
| `TargetFramework`           | The one target framework.                                                                              |
| `TreatWarningsAsErrors`     | Any compiler or analyzer warning fails the build.                                                      |
| `AnalysisLevel`             | The .NET analyzer rule set. The analyzers are part of the SDK, so do not add the NetAnalyzers package. |
| `EnforceCodeStyleInBuild`   | Runs the `IDE` style rules in a command-line build.                                                    |
| `GenerateDocumentationFile` | On, so that `IDE0005` reports an unused `using`.                                                       |
| `NoWarn`                    | Turns off `CS1591` and `CS1573`, which ask for a doc comment on every public member and parameter.     |
| `EnableDynamicLoading`      | Required, because Cove loads every extension at runtime.                                               |

`Directory.Build.targets` adds the Sonar C# analyzer to every project. The pre-commit hook checks only
the files you staged, so a clean commit does not mean a clean solution.

## Package versions

Add a NuGet version to `Directory.Packages.props`, and leave the version out of the `.csproj`. Read the
comment on an entry before you change it. Some versions are held back for a reason.

`Cove.Sdk` and `Cove.Plugins` are the exception. They use `$(CoveSdkVersion)`, so Dependabot does not
raise them.

## Node packages and scripts

### More than one `package.json`

- the repo root: the shared tooling
- `website/`: the docs site
- `tests/e2e/`: the end-to-end harness
- `extensions/*/e2e/`: each extension's suite
- each extension's UI project, such as `extensions/Renamer/src/Renamer.Ui/`
- `shared/ui-shared/`: no scripts and no dependencies

`npm run <script>` uses the nearest `package.json`, so **the same script name does different things in
different directories**:

| Script          | At the repo root                 | In a UI project                             | Elsewhere                                                               |
| --------------- | -------------------------------- | ------------------------------------------- | ----------------------------------------------------------------------- |
| `test`          | Tests the scripts in `scripts/`. | Generates the wire types, then runs Vitest. | `tests/e2e/` runs Playwright. `extensions/*/e2e/` runs that suite only. |
| `generate:wire` | Generates for every extension.   | Generates for that extension.               | -                                                                       |
| `build`         | Not defined.                     | Builds the UI bundle.                       | `website/` builds the docs site.                                        |

### Installs

Only `tests/e2e/` and `extensions/*/e2e/` are npm workspaces. The UI projects and `website/` each have
their own lockfile, so run `npm ci` in each one. Use `cd <dir> && npm ci`, not
`npm ci --prefix <dir>`.

At the root, use plain `npm ci`. `npm ci --no-workspaces` is smaller and is enough for ESLint and the
wire types, but `knip` and the Whisparr Sync typecheck fail without the workspaces.

### The root `package.json`

| Field             | What it does                                                                                         |
| ----------------- | ---------------------------------------------------------------------------------------------------- |
| `engines.node`    | The minimum Node version. `website/package.json` has its own.                                        |
| `volta.node`      | The exact Node version. CI and Volta use it, and each UI project points to it.                       |
| `workspaces`      | The directories npm treats as workspaces.                                                            |
| `overrides`       | Forces the version of an indirect dependency.                                                        |
| `devDependencies` | The shared tooling: formatter, linter, dead-code and copy-paste checks, hook runner, wire generator. |
| `prepare`         | Installs the pre-commit hook. See [The pre-commit hook](./development#the-pre-commit-hook).          |

## Style and check configuration

No extension has a copy of these files. A new extension adds its projects to `CoveExtensions.slnx`, its
workspaces to `.knip.json` and a class check to `lefthook.yml`. The other files need no edit.

| File                          | What it controls                                                               |
| ----------------------------- | ------------------------------------------------------------------------------ |
| `.editorconfig`               | Encoding, line endings, indentation, and the C# style and analyzer severities. |
| `.prettierrc.json`            | Prettier's options.                                                            |
| `.prettierignore`             | What Prettier skips.                                                           |
| `eslint.config.mjs`           | ESLint for every UI and every `.mjs` and `.cjs` script.                        |
| `.knip.json`                  | Dead files, unused exports and unused dependencies in TypeScript and scripts.  |
| `.jscpd.json`                 | The copy-paste check and its limit.                                            |
| `.syncpackrc.json`            | Different versions of one dependency across the `package.json` files.          |
| `.markdownlint-cli2.jsonc`    | The Markdown rules and the files they apply to.                                |
| `lefthook.yml`                | The pre-commit checks.                                                         |
| `CoveExtensions.slnx`         | The projects that the C# format and analyzer checks read.                      |
| `.github/workflows/sonar.yml` | SonarQube Cloud analysis and coverage import. It does not block a merge.       |

Before you edit one of them:

- **`.editorconfig`** makes `IDE0051`, `IDE0052` and `IDE0060` errors, so an unused private member or
  parameter fails the build.
- **`.prettierignore`** repeats entries from nested `.gitignore` files, because Prettier reads only the
  one in its working directory. It also skips lockfiles, `wire/openapi.json` and the wire snapshots.
  Tests compare the exact text of the last two.
- **`eslint.config.mjs`** finds each UI through `extensions/catalog.json`. It skips the generated wire
  types and `website/`.
- **`.knip.json`** has an `ignoreDependencies` list for packages that Cove provides or only a config
  file uses. An entry added to hide a finding also hides later findings of that kind.
- **`.jscpd.json`** fails above a percentage of copied lines. It skips generated code, the docs site and
  the end-to-end suites, but it counts C# and UI unit tests.
- **`.syncpackrc.json`** lists its files in `source`, because npm's workspace list misses the UI
  projects. Each ignored group has its reason in `label`.
- **`.markdownlint-cli2.jsonc`** has the file list. A path on the command line adds to that list and
  does not replace it.

## The extension registry

`extensions/catalog.json` lists the extensions and what CI does with each one. See
[The catalog is the registry](./architecture#the-catalog-is-the-registry).

## Environment variables

| Variable                  | What it does                                                                                                                             | Read by                                                                                                                                                                       |
| ------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `COVE_REPO`               | The root of a Cove checkout. Selects `source` and wins over `../cove`.                                                                   | `Directory.Build.props`, `scripts/check-host-imports.mjs`, `scripts/check-host-externals.mjs`, `scripts/generate-host-types.mjs`, `extensions/Renamer/scripts/deploy-dev.ps1` |
| `COVE_SOURCE_MODE`        | Forces `source` or `none`.                                                                                                               | `Directory.Build.props`                                                                                                                                                       |
| `COVE_HOME`               | The Cove data directory to deploy into. Required on macOS and Linux.                                                                     | `extensions/Renamer/scripts/deploy-dev.ps1`                                                                                                                                   |
| `COVE_E2E_IMAGE`          | The full image name for the end-to-end Cove. Wins over the repository and the tag.                                                       | `tests/e2e/lib/harness.mjs`                                                                                                                                                   |
| `COVE_E2E_TAG`            | The tag of the end-to-end Cove image.                                                                                                    | `tests/e2e/lib/harness.mjs`                                                                                                                                                   |
| `COVE_E2E_PORT`           | The host port of the end-to-end Cove. By default Docker assigns a free one. A fixed port serves one Cove at a time.                      | `tests/e2e/docker/docker-compose.yml`                                                                                                                                         |
| `COVE_E2E_NETWORK`        | The base name of the Docker networks that the end-to-end suite creates.                                                                  | `tests/e2e/lib/global-setup.mjs`                                                                                                                                              |
| `COVE_WIRE_DOC_UPDATE`    | Set to `1` to make the wire-document test write the document instead of comparing it.                                                    | `shared/Cove.Extensions.Shared.Testing/ExtensionOpenApiDocumentTests.cs`                                                                                                      |
| `COVE_TEST_SECOND_VOLUME` | A folder on another filesystem, for the tests that move a file across drives. They fail when the folder is missing or on the same drive. | `extensions/Renamer/src/Renamer.Tests/TestSupport/SecondVolume.cs`                                                                                                            |
| `CI`                      | In the end-to-end suite: a longer startup limit, fewer workers, retries, and no `test.only`.                                             | `tests/e2e/playwright.config.mjs`, `tests/e2e/lib/harness.mjs`                                                                                                                |
