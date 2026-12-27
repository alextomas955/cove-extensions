---
id: troubleshooting
title: Troubleshooting
sidebar_position: 3
description: Why no job starts after a scan, and what to do when the job stopped.
---

## No job starts after a scan

- **Cove has no metadata server.** Add one under **Settings → Data Sources & Data → Metadata Servers**,
  then run a scan.
- **No video needs research.** See [Which videos it takes](../research-after-scan#which-videos-it-takes).
- **The job is already running.** Only one runs at a time. It takes most videos you add meanwhile, and
  the next scan takes the rest.
- **The scan did not finish.** A cancelled scan does not start the job.
- **You added one video without a scan,** for example with a single download. The next scan takes it.

## The job stopped

| Message                                                   | What it means                                                                          | What to do                                                                                                                        |
| --------------------------------------------------------- | -------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------- |
| **Research stopped: the metadata servers did not answer** | The first 25 videos of a group all failed. One server that does not answer is enough.  | Under **Settings → Data Sources & Data → Metadata Servers**, select **Validate** beside each server. Correct it, then run a scan. |
| **Research stopped: a job it waited for did not finish**  | Cove's own job that makes the hashes or researches the videos failed or was cancelled. | Open that job in the job list to see why, then run a scan.                                                                        |

## A user who may not run Research started it

Every scan starts the job, so each user who may scan can start it. To prevent that, take the scan
permission away from the role, or disable the extension.
