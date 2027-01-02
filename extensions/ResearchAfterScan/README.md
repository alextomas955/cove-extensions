# Research After Scan

Research After Scan is a Cove extension (`com.alextomas955.researchafterscan`) that runs Cove's **Research**
for you each time a scan ends. Research is the part of Cove that finds the title, date, studio, performers and
tags of a video on a metadata server. Without the extension, you select the videos and start it yourself.

The extension takes your unmatched videos: those with no link to a scene on a metadata server. It fills empty
fields and adds performers, tags and URLs. It replaces only a cover that Cove made from the video itself.

![The same video before and after a scan. Before, it has only its file name. After, it has a title, date, studio, performers and cover.](https://raw.githubusercontent.com/alextomas955/cove-extensions/main/extensions/ResearchAfterScan/docs/img/before-after.jpg)

- It runs after every scan, as the job **[Research After Scan] Research unmatched videos**. You can close the browser.
- It has no settings of its own. It uses the metadata servers and the Research Defaults you have in Cove.
- **The first scan covers your whole library.** It researches every unmatched video, older ones too. On a
  large library that can take days.
- **Cove has no undo for Research.** Make a backup before the first scan.

## Requirements

- Cove 1.9.0 or later
- At least one metadata server in Cove

## Install

Not released yet, so **Discover** does not list it. After the release:

1. Select the gear icon at the top right of Cove, then **Extensions → Discover**.
2. Search for **Research After Scan**, then select **Install**.

## Documentation

- [Features](https://alextomas955.github.io/cove-extensions/extensions/research-after-scan) - what it does, in short animations.
- [Quick start](https://alextomas955.github.io/cove-extensions/extensions/research-after-scan/quick-start) - from a backup to the first results, and how to stop or undo it.
- [What it does to your videos](https://alextomas955.github.io/cove-extensions/extensions/research-after-scan/what-it-changes) - which videos it takes, what it changes and what it sends.
- [Troubleshooting](https://alextomas955.github.io/cove-extensions/extensions/research-after-scan/troubleshooting) - no job starts, or the job stopped.
- [Changelog](https://alextomas955.github.io/cove-extensions/extensions/research-after-scan/changelog).

To work on the code, see [Contributing](https://alextomas955.github.io/cove-extensions/contributing). The
C# test project is `src/ResearchAfterScan.Tests`, and the end-to-end suite is `--project=research-after-scan`.
