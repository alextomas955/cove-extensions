---
id: index
title: Research After Scan
slug: /
sidebar_position: 1
description: Find the title, date, studio, performers and tags of your unmatched videos each time a scan ends.
---

Research After Scan finds the details of your unmatched videos each time a scan ends: title, date,
studio, performers and tags. It starts **Research**, the part of Cove that looks a video up on your
metadata servers. You only select **Scan**.

![The same video before and after a scan. Before, it has only its file name. After, it has a title, date, studio, performers and cover.](./img/before-after.jpg)

## What it does

- **It starts by itself.** When a scan ends, the job **Research unmatched videos** starts. You can close
  the browser.
- **It has no page and no settings.** It uses the metadata servers and the Research Defaults you already
  set in Cove.
- **It takes your older videos too.** The first scan after you install it researches every unmatched
  video in your library, not only the new ones.

## Which videos it takes

It takes a video when all of these are true:

- The video has a file, and it is not a clip of another video.
- It has no link to a metadata server.
- It is not marked **Organized**.
- Research has no result for it yet, or the last result is **Failed**.

To leave a video out, mark it **Organized** before the next scan.

## What it changes

When Cove is sure enough of a match, Research:

- fills the title, studio code, details, director, date and studio when they are empty
- adds performers, tags and URLs
- sets the cover, if you did not choose one yourself
- links the video to the scene on the metadata server

It does not replace a value, a performer, a tag or a cover that is already there. It does not use your
scrapers.

It does not move, rename or delete your files. If you use Renamer with **Auto-rename on update**, Renamer
can rename a file after its details change.

## Where to start

- **New to Research After Scan?** Follow the [Quick start](./research-after-scan/quick-start). Make a
  backup before the first scan, because Cove has no undo for Research.
- **No job starts, or the job stopped?** See [Troubleshooting](./research-after-scan/troubleshooting).

## What you need

- Cove 1.9.0 or later.
- At least one metadata server in Cove.
