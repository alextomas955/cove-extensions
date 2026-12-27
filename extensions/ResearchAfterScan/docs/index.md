---
id: index
title: Research After Scan
slug: /
description: Cove researches your unmatched videos by itself each time a scan ends.
---

Research After Scan runs Cove's **Research** by itself each time a scan ends. Your videos get their
title, date, studio, performers and tags from your metadata servers, and you only select **Scan**.

It has no page and no settings. It uses the metadata servers and the Research Defaults you already set
in Cove.

**It also takes your older videos.** The first scan after you install it researches every unmatched video
in your library, not only the new ones. Read
[What this means for a large library](#what-this-means-for-a-large-library) first.

## Set it up

You need Cove 1.9.0 or newer.

1. In Cove, open **Settings → Data Sources & Data → Metadata Servers**. Make sure that at least one
   server is there.
2. Open **Settings → Data Sources & Data → Research & Batch Defaults**. Under **Research Defaults**,
   check how sure Cove must be of a match, and what Research may create.
3. Open **Settings → Extensions → Discover**. Search for **Research After Scan**, then select
   **Install**.
4. Open **Settings → Operations → Scan & Generate** and run a scan.

When the scan ends, the job **Research unmatched videos** starts. You can close the browser. Follow the
job under **Settings → Operations → Jobs**. It ends with a line that says how many videos were matched:

![The finished job Research unmatched videos, with the line Researched 3 videos: 3 matched, 0 not matched.](./img/job-finished.jpg)

## Which videos it takes

It takes a video when all of these are true:

- The video has a file, and it is not a clip of another video.
- It has no link to a metadata server.
- It is not marked **Organized**.
- Research has no result for it yet, or the last result is **Failed**.

To keep it away from a video, mark that video **Organized** before the next scan.

## What this means for a large library

- **It can take days.** Cove needs a perceptual hash (phash) to match a video well, and it makes one for
  each video that has none. That takes several seconds per video.
- **New videos come first.** It starts with the video you added last. Videos that failed before come
  last.
- **Your own scans can wait.** Cove makes the hashes for up to 250 videos at a time, and a scan starts
  after that group. This can take half an hour on a slow computer.
- **It asks your metadata servers about every one of these videos.** Cove sends the hashes. When a
  server does not know them, Cove also sends the title and the file name as search words.

To check the matches first, select some videos on the **Videos** page and run **Research** on them
yourself. Then install the extension.

## What it changes

When Cove is sure enough of a match, Research:

- fills the title, studio code, details, director, date and studio when they are empty
- adds performers, tags and web addresses
- sets the cover, if you did not choose one yourself
- links the video to the scene on the metadata server

It does not replace a value, a performer, a tag or a cover that is already there. It does not use your
scrapers.

It does not move, rename or delete your files. If you use Renamer with **Auto-rename on update**, Renamer
can rename a file after its details change.

## Stop it

- **Stop this job.** Open **Settings → Operations → Jobs** and cancel **Research unmatched videos**. The
  next scan continues with the videos that are left.
- **Stop it for good.** Open **Settings → Extensions → Installed Extensions**. Beside Research After
  Scan, select **Enabled**, so that it says **Disabled**. A job that is running stops.

## Look at the results

1. Open the **Videos** page and add the filter **Research Result**.
2. Choose a result:

   | Research Result           | What it means                                                               | What to do                                |
   | ------------------------- | --------------------------------------------------------------------------- | ----------------------------------------- |
   | **Applied**               | The video was matched.                                                      | Open some of them and check the match.    |
   | **Below confidence**      | A server has candidates, but none is certain.                               | Switch to **Tagger** view and choose one. |
   | **No candidates**         | No server knows the video.                                                  | Fill in the details yourself, or scrape.  |
   | **Failed**                | A server did not answer.                                                    | Nothing. The next scan tries again.       |
   | **Would apply (dry run)** | You tested Research on this video, so Research After Scan does not take it. | Run **Research** on it yourself.          |

## Undo it

Cove has no undo for Research, so make a backup before the first scan if you are not sure.

1. [Disable Research After Scan](#stop-it) first. If you do not, the next scan can change more videos.
2. For a few videos, use the **Research Result** filter with **Applied** to find them. Correct each one
   on its **Edit** tab, and remove its entry under **Remote IDs** when the scene is wrong. A later scan
   does not research these videos again.
3. For many videos, restore a backup from before the scan under **Settings → Operations → Backup &
   Restore**. This also takes back every other change you made since that backup.

## Troubleshooting

### No job starts after a scan

- **Cove has no metadata server.** Add one under **Settings → Data Sources & Data → Metadata Servers**,
  then run a scan.
- **No video needs research.** See [Which videos it takes](#which-videos-it-takes).
- **The job is already running.** Only one runs at a time. It takes most videos you add meanwhile, and
  the next scan takes the rest.
- **The scan did not finish.** A cancelled scan does not start the job.
- **You added one video without a scan,** for example with a single download. The next scan takes it.

### The job stopped

| Message                                               | What it means                                                                          | What to do                                                                                                                        |
| ----------------------------------------------------- | -------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------- |
| Research stopped: the metadata servers did not answer | The first 25 videos of a group all failed. One server that does not answer is enough.  | Under **Settings → Data Sources & Data → Metadata Servers**, select **Validate** beside each server. Correct it, then run a scan. |
| Research stopped: a job it waited for did not finish  | Cove's own job that makes the hashes or researches the videos failed or was cancelled. | Open that job in the job list to see why, then run a scan.                                                                        |

### A user who may not run Research started it

Every scan starts the job, so each user who may scan can start it. To prevent that, take the scan
permission away from the role, or disable the extension.
