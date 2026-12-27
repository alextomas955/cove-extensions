# Cove Extensions Monorepo

[![CI](https://github.com/alextomas955/cove-extensions/actions/workflows/ci.yml/badge.svg)](https://github.com/alextomas955/cove-extensions/actions/workflows/ci.yml)
[![CodeQL](https://github.com/alextomas955/cove-extensions/actions/workflows/codeql.yml/badge.svg)](https://github.com/alextomas955/cove-extensions/actions/workflows/codeql.yml)
[![License: AGPL v3](https://img.shields.io/badge/License-AGPL%20v3-blue.svg)](LICENSE)

Community extensions for [Cove](https://github.com/yourcove/cove), the self-hosted media library.

> **Community project.** These are personal, third-party extensions maintained by alextomas955.
> They are not affiliated with, or endorsed by, the Cove project.

**Docs, guides and screenshots: [alextomas955.github.io/cove-extensions](https://alextomas955.github.io/cove-extensions/)**

## Extensions

| Extension                                            | What it does                                                                                                                                                                              | Docs                                                                                                     |
| ---------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------- |
| [Renamer](extensions/Renamer/)                       | Names your videos, images, audio and text documents from the metadata Cove holds, and can sort them into folders. Preview first, undo for 7 days.                                         | [Quick start](https://alextomas955.github.io/cove-extensions/extensions/renamer/quick-start)             |
| [Whisparr Sync](extensions/WhisparrSync/)            | Use Whisparr from inside Cove: monitor studios, performers and scenes, find the scenes you are missing, and get the downloads added to your library. Needs Whisparr v5. Not released yet. | [Quick start](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/quick-start)       |
| [Research After Scan](extensions/ResearchAfterScan/) | Finds the title, date, studio, performers and tags of your unmatched videos each time a scan ends. Fills empty fields only. Not released yet.                                             | [Quick start](https://alextomas955.github.io/cove-extensions/extensions/research-after-scan/quick-start) |

## Install an extension

In Cove, open **Settings → Extensions → Discover**. Search for the extension, then select **Install**.
Each extension's quick start covers the rest.

## For contributors

The rest of this file is for people working on the code. The
[Contributing](https://alextomas955.github.io/cove-extensions/contributing) section of the docs site
has the full guides, including [Writing docs](https://alextomas955.github.io/cove-extensions/contributing/writing-docs).

This repository holds every extension in one place, following
[yourcove](https://github.com/yourcove)'s `multi-extension-repo-template` pattern. Extensions are
registered in [`extensions/catalog.json`](extensions/catalog.json), which CI reads to compute its build
matrix.

### Building

The solution and an extension's `npm run verify` both need a Cove source checkout beside this repo, at
`../cove`. [Get a first build](https://alextomas955.github.io/cove-extensions/contributing/getting-started) covers the
setup.

```sh
dotnet build CoveExtensions.slnx
```

Before you build or verify an extension's frontend, generate its wire types from the repo root. They are
gitignored, so a fresh clone has none:

```sh
npm ci
npm run generate:wire
```

[Configuration](https://alextomas955.github.io/cove-extensions/contributing/configuration) explains how
a build finds Cove and where the package versions are set.

### Adding an extension

Follow [`CONTRIBUTING.md`](CONTRIBUTING.md#add-an-extension).

### Docs

- User docs for each extension live in `extensions/<Name>/docs/`, with its changelog at
  `extensions/<Name>/CHANGELOG.md`. The docs site reads them from there.
- Repo-wide process docs are on the site under Contributing:
  [Branching](https://alextomas955.github.io/cove-extensions/contributing/branching),
  [Releasing](https://alextomas955.github.io/cove-extensions/contributing/releasing) and
  [Add an end-to-end suite](https://alextomas955.github.io/cove-extensions/contributing/authoring-e2e).

## License

Copyright (C) 2026 alextomas955

Licensed under the [GNU Affero General Public License v3.0](LICENSE) (AGPL-3.0).
