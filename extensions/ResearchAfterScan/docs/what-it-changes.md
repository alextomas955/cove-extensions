---
id: what-it-changes
title: What it does to your videos
sidebar_position: 3
description: Which videos Research After Scan takes, how to leave a video out, which fields it fills, and what it sends to your metadata servers.
---

Research After Scan starts Cove's **Research** for your unmatched videos each time a scan ends. An unmatched
video is one that has no link to a scene on a metadata server.

## Which videos it takes

It takes a video when all of these are true:

- The video has a file, and it is not a clip of another video.
- It has no link to a scene on a metadata server.
- It is not marked **Organized**.
- Research has no result for it yet, or the last result is **Failed**.

The first scan after you install it takes your older videos too, not only the new ones.

## Leave a video out

Mark the video **Organized** before the next scan. Open it and select the check mark near the stars. It turns
green.

![On the Videos page, a video that shows only its file name is opened. The check mark near the stars is selected and turns green.](./img/mark-organized.webp)

To mark many videos at once:

1. On the **Videos** page, move the pointer over a card and select the checkbox in its top left corner. Do this
   for each video.
2. Select **Edit** in the bar above the videos.
3. Select **Organized**, then **True**, then **Apply**.

## What it changes

When Cove is sure enough of a match (95 % unless you change it), Research:

- fills the title, studio code, details, director, date and studio when they are empty
- adds performers, tags and URLs
- sets the cover, if you did not choose one yourself
- links the video to the scene on the metadata server

It does not replace a value, a performer or a tag that is already there. A cover that Cove made from the video
itself is replaced.

It does not move, rename or delete your files. If you use Renamer with **Auto-rename on update**, Renamer can
rename a file after its details change.

To take a change back, see [Undo it](./quick-start#undo-it).

## What it sends to your metadata servers

Cove sends the fingerprint of each unmatched video. When a server does not know it, Cove also sends the
title and the file name as search words.

## Who can start it

Every scan starts the job, so each user who may scan can start it, even without the permission to run
Research. To prevent that, take the scan permission away from the user's role.
