# Whisparr Sync

A Cove extension (`com.alextomas955.whisparrsync`) that connects Cove to the Whisparr v5 instance
you configure, calling out to it over the network with an API key you supply and Cove holds
server-side.

What exists today is a settings tab that checks the setup, lists the instance's own health messages,
tests a connection, reports the version the instance answered with, and registers Cove's import callback in the
instance at the first address of this computer the instance can reach; the import path behind that callback, which brings a delivered file into the Cove library;
and a Whisparr control on studio and performer pages and in their selection bars that monitors and
unmonitors an entity on the connected instance, registers the scenes Cove holds that the instance's
catalogue does not, links the files Cove already holds for it into place by giving each one a second
name in a folder this extension owns inside the user's own library paths and registering the entity
there, and asks Whisparr to search for what a monitored entity wants; and a Missing tab on studio and performer
pages that lists the scenes the instance has for the entity and the library does not have, says
whether Whisparr has each scene and where it is in Whisparr's download queue, and marks one scene,
a selection or the whole list wanted; and a button in
the videos, studios and performers list toolbars that puts a badge on every card on the page saying
what the connected instance has for it, reading only and asking the instance once per card; and a
Whisparr tab on a scene's own page that states what the instance has for that scene, including
where it is in the download queue, and adds,
monitors, searches for or excludes it, or gives Whisparr a file Cove holds that Whisparr lacks. A
Whisparr button in the videos selection bar applies one of those actions, or removes an exclusion,
to a whole selection of scenes as one background job. With **Link new files after each Cove scan**
turned on, each Cove library scan also starts a background job that links the files the scan added
to the scenes Whisparr already has. The same job starts when you identify the scene of a new file
after its scan. So this extension changes your library
and changes what a third party monitors. Only its separately named search actions ask Whisparr to
search and download: on a studio, performer or scene, on a Missing card, and on a selection of any
of these.

The scene tab, the Whisparr control's menu and each Missing card that Whisparr has an entry for
link to that item's own page in Whisparr's web interface, opened in a new tab.

On the settings tab you also choose the quality profile that Cove gives to each studio, performer
and scene it adds to Whisparr. The tab lists each Cove library path with its path in Whisparr, which
you can correct. Cove picks the Whisparr root folder from where the files are.

The settings tab also lists the newest files Whisparr imported that Cove did not take in, under the
reason. Most files have a **Try again** button that runs the import for that file again.

A Whisparr Sync widget for Cove's home dashboard states how many items are in Whisparr's download
queue and when the last import arrived, or that the setup is not finished. It changes nothing.

Cove shows the settings tab only to an account that may change application settings. Every control
that changes Whisparr needs permission to configure extensions. Outside the settings tab, an account
without it sees each such control as unavailable, with that reason. The scene tab shows the reason in
place of its buttons. The
[Settings reference](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/settings#who-can-open-and-change-these-settings)
lists the permission each part needs.

Every action that changes Whisparr stays unavailable while a setup check fails, except the buttons that
fix the setup itself. The message links
to the settings tab, which shows which check failed. The checks are
the connection, the metadata source, Whisparr's root folders, Whisparr's automatic folder renaming
and hard-link settings, Cove's write access to the library paths, and the registered import
callback. Two more
checks only warn and block nothing: whether Cove has a metadata server for Whisparr's metadata
source, and whether Whisparr's Monitor New Items setting is on. Until Cove has that metadata
server, it holds Whisparr's imports and takes them in once the server is added. The
[Settings reference](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/settings#setup-check)
says what each check means, and
[Troubleshooting](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/troubleshooting#a-setup-check-fails)
says how to fix each one.

While the Renamer extension is on, this extension turns Whisparr's **Rename Movies**, **Rename
Scenes** and **Automatically Rename Folders and Files** off, so that only Renamer names your files. It
turns the first two back on only when you ask, once Renamer is off. Without Renamer it leaves those two
as you set them. The third must be off for setup to pass, with or without Renamer.

It also calls a second third party: the metadata source the connected Whisparr uses, StashDB or
ThePornDB, using the key Cove already holds for it. It asks for a scene count, a name lookup, covers
the instance does not have, and the details of imported scenes. The browser fetches cover images
straight from that source.

## Documentation

**Start with the user documentation:**

- **[Whisparr Sync docs](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync)** - overview and index
- **[Quick start](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/quick-start)** - from install to a first download that arrives in Cove
- **[Monitor a studio or a performer](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/monitoring)** - the entity control, the two scopes and what each costs
- **[Link the files you already own](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/linking)** - what appears in the library paths and what Whisparr's file list shows
- **[Browse what you do not own](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/missing)** - the Missing tab and what its number counts
- **[Show Whisparr status on library cards](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/library-status)** - the toolbar button, the card badge and what turning the badges on costs
- **[Control one scene, or a selection of scenes](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/scenes)** - the scene tab, its buttons and the selection bar's six rows
- **[Troubleshooting](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/troubleshooting)** - what each message means, and the fix
- **[Settings reference](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/settings)** - the setup check and every setting on the tab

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
