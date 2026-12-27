# Research After Scan

Research After Scan is a Cove extension (`com.alextomas955.researchafterscan`) that runs Cove's Research
on your unmatched videos each time a scan ends. It fills empty fields only.

- **Nothing to press.** Scan as you always do. The job **Research unmatched videos** then starts by
  itself, and you can close the browser.
- **Nothing to set.** It uses the metadata servers and the Research Defaults you have in Cove.
- **Older videos too.** The first scan researches every unmatched video in your library. On a large
  library that can take days.

## Requirements

- Cove 1.9.0 or later
- At least one metadata server in Cove

## Documentation

[Research After Scan](https://alextomas955.github.io/cove-extensions/extensions/research-after-scan) says
which videos it takes, what it changes, how to stop it and how to undo it.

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

The end-to-end suite needs Docker. Run it from `tests/e2e/`:

```sh
npm test -- --project=research-after-scan
```

## Releasing

A release is cut by pushing a tag of the form `research-after-scan/v<semver>`. See the repo-wide
[Releasing](https://alextomas955.github.io/cove-extensions/contributing/releasing) guide.
