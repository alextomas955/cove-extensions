# Whisparr Sync

Whisparr Sync is a Cove extension (`com.alextomas955.whisparrsync`) that connects your library to
Whisparr v5. It shows which scenes you are missing, and adds what Whisparr downloads to your library.

![The Missing tab of a studio, listing scenes Whisparr has and the library does not, each with its state and buttons to monitor it and search for it.](docs/img/missing-scenes.jpg)

- **See what you are missing.** A **Missing** tab on each studio and performer page lists the scenes
  Whisparr has and you do not.
- **Monitor from Cove.** Monitor a studio, a performer, one scene or a selection.
- **Get downloads in your library.** When Whisparr imports a file, Cove adds it with its details.
- **Show Whisparr what you have.** Cove links your files to Whisparr's scenes with hard links, so no
  file is moved or copied.

Only the search actions ask Whisparr to search. A monitored scene can also download when Whisparr
finds a release by itself.

## Requirements

- Cove 1.9.0 or later
- Whisparr v5, and its API key
- A Whisparr root folder that is one of your Cove library paths, or a folder inside one
- In Cove, a metadata server for the source Whisparr uses, StashDB or ThePornDB

## Documentation

- [Quick start](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/quick-start) - from install to a first download that arrives in Cove.
- [Monitor a studio or a performer](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/monitoring), [control scenes](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/scenes) and [browse the Missing tab](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/missing).
- [Link the files you have](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/linking) and [show Whisparr status on cards](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/library-status).
- [Troubleshooting](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/troubleshooting) - what each message means, and the fix.
- [Settings reference](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/settings) - the setup check and every setting.

The rest of this file is for contributors working on the extension itself.

## Layout

| Path                                          | Role                                                                            |
| --------------------------------------------- | ------------------------------------------------------------------------------- |
| `src/WhisparrSync/`                           | The extension class library (`IExtension`) - the load manifest and its API.     |
| `src/WhisparrSync.Ui/`                        | The settings panel bundle (React/TypeScript → `dist/index.mjs`).                |
| `src/WhisparrSync.Tests/`                     | Unit tests, including the wire-document drift check.                            |
| `wire/openapi.json`                           | The wire contract, emitted from the shipped registrations - never authored.     |
| `e2e/`                                        | This extension's Playwright suite (run through the shared `tests/e2e` harness). |
| `registry/com.alextomas955.whisparrsync.json` | The registry manifest for this extension.                                       |

## Build and test

Build the whole monorepo (including this extension) from the repo root:

```sh
dotnet build CoveExtensions.slnx
```

Run this extension's unit tier:

```sh
dotnet test --project src/WhisparrSync.Tests/WhisparrSync.Tests.csproj
```

## Frontend (the settings panel)

The panel's wire types, its HTTP client and its TanStack Query helpers are generated from the
committed OpenAPI document and gitignored, so generate them from the repo root before the first
frontend command on a fresh clone:

```sh
npm ci
npm run generate:wire
```

Then, from `src/WhisparrSync.Ui/`:

```sh
npm ci            # first time only
npm run verify    # typecheck + format:check + check-classes + check-host-imports + tests
npm run build     # rebuild dist/index.mjs
```

`npm run typecheck` and `npm run test` regenerate the wire types themselves, so `verify` works once
the root install exists.

`dist/` is build output and is not committed - it is gitignored. CI rebuilds the bundle from source
with `npm run build` and packages the freshly built `dist/index.mjs` into the release, so you do not
need to build or commit the bundle for a normal source change.

## Releasing

A release is cut by pushing a tag of the form `whisparr-sync/v<semver>` (e.g.
`whisparr-sync/v1.0.0`). See the repo-wide
[Releasing](https://alextomas955.github.io/cove-extensions/contributing/releasing) guide for the full
process.

Nothing is published yet, and `registry/com.alextomas955.whisparrsync.json` says so with an empty
`versions` list. A release needs a row in that list for its version. A tag pushed without one fails
before anything is built, so add the row first.
