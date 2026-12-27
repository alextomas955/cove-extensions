---
id: troubleshooting
title: Troubleshooting
sidebar_position: 3
description: Why no job starts after a scan, why it takes long, and what to do when the job stopped.
---

## No job starts after a scan

- **Cove has no metadata server.** [Add one](./quick-start#2-check-your-metadata-servers), then run a
  scan.
- **The extension is off.** Under **Settings → Extensions → Installed Extensions**, Research After Scan
  must say **Enabled**.
- **No video needs research.** See [Which videos it takes](../research-after-scan#which-videos-it-takes).
- **The job is already running.** Look for it under **Settings → Operations → Jobs**. Only one runs at a
  time. It takes most videos you add meanwhile, and the next scan takes the rest.
- **The scan did not finish.** A cancelled scan does not start the job.
- **You added one video without a scan,** for example with a single download. The next scan takes it.

## It takes very long

- **It can take days on a large library.** Cove makes a fingerprint of the picture for each video that has
  none. That takes several seconds per video.
- **New videos come first.** It starts with the video you added last. Videos that failed before come
  last.
- **Your own scans can wait.** Cove makes the fingerprints for up to 250 videos at a time, and a scan
  starts after that group. This can take half an hour on a slow computer.

## What it sends to your metadata servers

Cove sends the fingerprint of each unmatched video. When a server does not know it, Cove also sends the
title and the file name as search words.

## The job stopped

The job's message is in the list under **Settings → Operations → Jobs**.

| Message                                                   | What it means                                                                                | What to do                                                                                                                                                       |
| --------------------------------------------------------- | -------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Research stopped: the metadata servers did not answer** | The first 25 videos of a group all failed. One server that does not answer is enough.        | Under **Settings → Data Sources & Data → Metadata Servers**, select **Validate** below each server. Correct each server without a green answer, then run a scan. |
| **Research stopped: a job it waited for did not finish**  | Cove's own job that makes the fingerprints or researches the videos failed or was cancelled. | Read the message of that job in the list, then run a scan.                                                                                                       |

## Another user started it

Every scan starts the job, so each user who may scan can start it, also without the permission to run
Research. To prevent that, take the scan permission away from the user's role.
