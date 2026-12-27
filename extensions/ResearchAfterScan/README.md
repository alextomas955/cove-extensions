# Research After Scan

Research After Scan is a Cove extension (`com.alextomas955.researchafterscan`) that finds the title, date,
studio, performers and tags of your unmatched videos each time a scan ends. An unmatched video is one that has no link to a scene
on a metadata server. The extension fills empty fields and adds performers, tags and URLs. It does not
replace what is already there.

![The same video before and after a scan. Before, it has only its file name. After, it has a title, date, studio, performers and cover.](docs/img/before-after.jpg)

- **It starts by itself.** Scan as you always do. The job **Research unmatched videos** then starts, and
  you can close the browser.
- **It has no settings of its own.** It uses the metadata servers and the Research Defaults you have in
  Cove.
- **It takes your older videos too.** The first scan researches every unmatched video in your library. On
  a large library that can take days.
- **Cove has no undo for Research.** Make a backup before the first scan.

## Requirements

- Cove 1.9.0 or later
- At least one metadata server in Cove

## Install

Not released yet, so **Discover** does not list it. After the release:

1. Select the gear icon at the top right of Cove, then **Extensions → Discover**.
2. Search for **Research After Scan**, then select **Install**.

## Documentation

- [Overview](https://alextomas955.github.io/cove-extensions/extensions/research-after-scan) - which videos it takes and what it changes.
- [Quick start](https://alextomas955.github.io/cove-extensions/extensions/research-after-scan/quick-start) - from a backup to the first results, and how to stop or undo it.
- [Troubleshooting](https://alextomas955.github.io/cove-extensions/extensions/research-after-scan/troubleshooting) - no job starts, or the job stopped.
- [Changelog](https://alextomas955.github.io/cove-extensions/extensions/research-after-scan/changelog).

The rest of this file is for contributors working on the extension itself.

## Layout

| Path                                               | Role                                                                            |
| -------------------------------------------------- | ------------------------------------------------------------------------------- |
| `src/ResearchAfterScan/`                           | The extension class library. It has no UI bundle and no routes.                 |
| `src/ResearchAfterScan.Tests/`                     | The backend suite. Needs a `../cove` source checkout.                           |
| `e2e/`                                             | This extension's Playwright suite (run through the shared `tests/e2e` harness). |
| `registry/com.alextomas955.researchafterscan.json` | The registry manifest for this extension.                                       |

## Build and test

From the repo root:

```sh
dotnet build CoveExtensions.slnx
dotnet test --project extensions/ResearchAfterScan/src/ResearchAfterScan.Tests/ResearchAfterScan.Tests.csproj
```

Both commands need a `../cove` sibling checkout, or `COVE_REPO` pointed at one. Without it the build
stops with one error rather than running a smaller set.

The end-to-end suite needs Docker. Run it from `tests/e2e/`:

```sh
npm test -- --project=research-after-scan
```

## Releasing

A release is cut by pushing a tag of the form `research-after-scan/v<semver>`. See the repo-wide
[Releasing](https://alextomas955.github.io/cove-extensions/contributing/releasing) guide.
