# Whisparr Sync

Whisparr Sync is a Cove extension (`com.alextomas955.whisparrsync`) that connects Cove to
Whisparr v5, so that you can use Whisparr from inside Cove. Monitor studios, performers and scenes, find
the scenes you are missing, and get the downloads added to your library.

![The Missing tab of a studio, listing scenes Whisparr has and the library does not, each with its state and buttons to monitor it and search for it.](docs/img/missing-scenes.jpg)

- **You control Whisparr from Cove.** Monitor a studio, a performer, one scene or a selection.
- **You see what you are missing.** A **Missing** tab on each studio and performer page lists the scenes
  Whisparr has and you do not.
- **Downloads arrive by themselves.** When Whisparr imports a file, Cove adds it to your library with its details.
- **Whisparr knows what you have.** Your own files stay where they are. None are moved, copied or renamed.

## Requirements

- Cove 1.9.0 or later
- Whisparr v5, and its API key. To download, Whisparr needs an indexer and a download client
- The folder where Whisparr keeps its files (its root folder) must be a Cove library path, or a folder inside one
- In Cove, a metadata server for the source Whisparr uses, StashDB or ThePornDB

## Install

Not released yet, so **Discover** does not list it. After the release:

1. Select the gear icon at the top right of Cove, then **Extensions → Discover**.
2. Search for **Whisparr Sync**, then select **Install**.

## Documentation

- [Quick start](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/quick-start) - from install to a first download that arrives in Cove.
- [Get the scenes you are missing](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/get-missing-scenes), [monitor a studio or performer](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/monitor-studio-or-performer) and [control one or more scenes](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/control-scenes).
- [Link the files you have](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/link-your-files) and [use Whisparr Sync with Renamer](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/use-with-renamer).
- [Show Whisparr status on cards](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/show-status-on-cards).
- [Troubleshooting](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/troubleshooting) - what to do when something does not work.
- [Settings reference](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/settings) - the setup check and every setting.
- [Changelog](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/changelog).

The rest of this file is for contributors working on the extension itself.

## Layout

| Path                                          | Role                                                                             |
| --------------------------------------------- | -------------------------------------------------------------------------------- |
| `src/WhisparrSync/`                           | The extension class library (`IExtension`) - the load manifest and its API.      |
| `src/WhisparrSync.Ui/`                        | The UI bundle: every page, tab and button (React/TypeScript → `dist/index.mjs`). |
| `src/WhisparrSync.Tests/`                     | Unit tests, including the wire-document drift check.                             |
| `wire/openapi.json`                           | The OpenAPI document of the routes. A test writes it, so do not edit it by hand. |
| `e2e/`                                        | This extension's Playwright suite (run through the shared `tests/e2e` harness).  |
| `registry/com.alextomas955.whisparrsync.json` | The registry manifest for this extension.                                        |

## Build and test

Build the whole monorepo (including this extension) from the repo root:

```sh
dotnet build CoveExtensions.slnx
```

Run this extension's unit tier:

```sh
dotnet test --project extensions/WhisparrSync/src/WhisparrSync.Tests/WhisparrSync.Tests.csproj
```

Both commands need a `../cove` sibling checkout, or `COVE_REPO` pointed at one. Without it the build
stops with one error rather than running a smaller set.

## Frontend

The UI's wire types, its HTTP client and its TanStack Query helpers are generated from the
committed OpenAPI document and gitignored, so generate them from the repo root before the first
frontend command on a fresh clone:

```sh
npm ci
npm run generate:wire
```

Then, from `src/WhisparrSync.Ui/`:

```sh
npm ci            # first time only
npm run verify    # typecheck + check-classes + check-host-imports + tests
npm run build     # rebuild dist/index.mjs
```

`npm run typecheck` and `npm run test` regenerate the wire types themselves. `verify` also needs the
`../cove` checkout, because it reads the host's component types from there.

Do not commit `dist/`. CI builds the bundle from source.

## Releasing

A release is cut by pushing a tag of the form `whisparr-sync/v<semver>` (e.g.
`whisparr-sync/v1.0.0`). See the repo-wide
[Releasing](https://alextomas955.github.io/cove-extensions/contributing/releasing) guide for the full
process.

Nothing is published yet, and `registry/com.alextomas955.whisparrsync.json` says so with an empty
`versions` list. A release needs a row in that list for its version. A tag pushed without one fails
before anything is built, so add the row first.
