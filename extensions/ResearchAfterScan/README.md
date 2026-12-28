# Research After Scan

Research After Scan is a Cove extension (`com.alextomas955.researchafterscan`) that finds the title, date,
studio, performers and tags of your unmatched videos each time a scan ends. An unmatched video is one that has no link to a scene
on a metadata server. The extension fills empty fields and adds performers, tags and URLs. It does not
replace what is already there.

![The same video before and after a scan. Before, it has only its file name. After, it has a title, date, studio, performers and cover.](https://raw.githubusercontent.com/alextomas955/cove-extensions/main/extensions/ResearchAfterScan/docs/img/before-after.jpg)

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

To work on the code, see [Contributing](https://alextomas955.github.io/cove-extensions/contributing). The
C# test project is `src/ResearchAfterScan.Tests`, and the end-to-end suite is `--project=research-after-scan`.
