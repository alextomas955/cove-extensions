---
sidebar_position: 6
---

# Monorepo architecture

This repo holds several extensions that are released separately, and the code they share. This page
says where each fact is declared and which files read it. For the shape of the code inside an
extension, read [Extension authoring patterns](./authoring-patterns).

## The catalog is the registry

Declare an extension in `extensions/catalog.json`. CI builds, tests and releases every entry, so a new
entry needs no workflow edit. The paths of an extension's projects, manifest, UI and tests are not in
that file. `readCatalog` in `scripts/repo-files.mjs` derives them from the entry's `path` and `name`,
and `scripts/validate-extension-repo.mjs` fails when a project, the UI folder or the
`e2e` folder is missing.

- An extension whose `extension.json` declares a `jsBundle` gets the frontend steps.
- Every extension needs an `e2e` folder. The end-to-end job runs the suite in it.
- `artifacts` is the exact file set that ships. The packer copies those files and nothing else, and it
  fails when one is missing.
- Every C# project of an entry must also be in `CoveExtensions.slnx`. The format check
  reads that solution, and the validator fails when a project is missing from it.

CI has no `paths:` filter on pull requests, so every entry builds every time.

## Cove is wired once, at the root

`Directory.Build.props` decides where Cove comes from, and `Directory.Build.targets` stops a build it
cannot satisfy. See [Cove source selection](./configuration#cove-source-selection).

The same targets file adds `Cove.Sdk` to every project. `Cove.Sdk` brings `Cove.Plugins` and
`Cove.Core` with it, so an extension's `.csproj` adds no Cove reference.

Do not add `Cove.Sdk` to a `*.Tests` project either. It gets the SDK through the extension project. A
second, direct reference removes `Cove.Sdk.dll` from the test output, and the tests then fail with
"Could not load file or assembly 'Cove.Sdk'".

Package versions are in `Directory.Packages.props`. See
[Package versions](./configuration#package-versions).

## Host-provided assemblies

Never ship an assembly that Cove already loads: `Cove.Core`, `Cove.Plugins`, `Cove.Sdk`, EF Core,
Npgsql or Pgvector. `Cove.Sdk.targets` in Cove's repo has the exact list and removes those files from the build and publish
output. Cove normally uses the copy it has, so a bundled one only adds size and a warning at load. If
the bundled copy does load, its types differ from the host's, and casts and dependency injection fail
with no error.

The NuGet package imports `Cove.Sdk.targets` by itself. A local Cove checkout does not, so the root
`Directory.Build.targets` imports it. Keep that import, or `Cove.Core.dll` leaks into local builds only.

A dependency that must ship, such as `System.IO.Hashing` in Renamer, is a normal reference in the
extension's `.csproj` and a name in the catalog entry's `artifacts`.

## Shared code

| Folder                                        | What it holds                                                                           |
| --------------------------------------------- | --------------------------------------------------------------------------------------- |
| `shared/Cove.Extensions.Shared/`              | C# that ships inside each extension's package.                                          |
| `shared/ui-shared/`                           | TypeScript, React and the Vite config for every UI. Used as source, with no build step. |
| `shared/Cove.Extensions.Shared.Testing/`      | C# test helpers that work without a Cove checkout.                                      |
| `shared/Cove.Extensions.Shared.Testing.Cove/` | C# test helpers that need Cove's source, such as a real `CoveContext`.                  |
| `shared/Cove.Extensions.Shared.Tests/`        | The tests of the shared C# package.                                                     |

[Extension authoring patterns](./authoring-patterns#shared-code) says what belongs in `shared/`.

Rules for `shared/ui-shared`:

- Each UI bundles its source. A package it imports ships in every bundle, unless Cove serves it.
- The source imports the libraries that Cove serves by their npm names, such as `react`. The build
  writes them as `@cove/runtime/*`, from the `HOST_MODULES` map in `vite/createExtensionViteConfig.ts`.
- An npm module that Cove serves and the map lacks is bundled with no build error. A second React
  breaks hooks at runtime.

An extension's test project references `Cove.Extensions.Shared.Testing.Cove`, which refuses to build
without a Cove checkout. Keep that reference out of `Cove.Extensions.Shared.Tests`, because CI runs that
suite without a checkout.

## The wire contract

The C# endpoint handlers are the source of truth for what the UI sends and receives.

1. A test builds an OpenAPI document from the extension's registered routes and compares it with the
   committed `extensions/<Name>/wire/openapi.json`. It fails when they differ.
2. `scripts/generate-wire-types.mjs` turns that document into the UI's `src/wire/` folder, which is
   gitignored.

Generate the wire types before a UI typecheck, a UI test or the root lint. Without them those commands
report errors in files you did not change. See
[Regenerate the wire types after a handler change](./development#regenerate-the-wire-types-after-a-handler-change)
for the commands, and [The wire contract](./authoring-patterns#the-wire-contract) for the rules.

## Where documentation lives

The docs site is a Docusaurus package in `website/`. Repo-wide pages are in `website/docs/`. Each
extension's pages are in `extensions/<Name>/docs/`, and the site reads them from there.

`website/docusaurus.config.ts` builds each extension's docs section, menu item, footer link and search
entry from `extensions/catalog.json`. The address is the entry's `tagPrefix` without the slash, and the
label is the `name` in `extension.json`. A new page needs no edit there. A new extension needs a
card on the home page and a logo in `website/static/img/`. See
[`CONTRIBUTING.md`](https://github.com/alextomas955/cove-extensions/blob/main/CONTRIBUTING.md#add-an-extension).

[Writing docs](./writing-docs) has the link and Markdown rules.
