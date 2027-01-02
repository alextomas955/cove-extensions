---
id: feature-movies
title: Feature movies from Whisparr
sidebar_position: 9
description: What Cove does with the feature movies that Whisparr imports, and how to move their files.
---

Each feature movie that Whisparr imports after you connect it becomes one video in Cove. Cove does not add the
movies Whisparr already had.

Add, monitor, search for and remove movies in Whisparr itself. Actions on several videos in Cove skip them, and the
result counts them, such as _1 skipped (movie)_.

## What you see in Cove

The video has the title, date, description and web page of the movie. It needs no ID of its own in Cove.

The **Whisparr** tab of the video shows **Movie** beside **Type**, if Whisparr monitors the movie, and the quality of
the file. It has no buttons that change the movie, so select **Open in Whisparr** for that.

On the **Videos** page, the card has the same badges as a scene. A movie is never **Excluded**, because Cove does not
read that for a movie. **Not added** means that the movie is no longer in Whisparr. The video stays in Cove, and you
can add the movie again in Whisparr.

When you delete the video, Cove tells Whisparr, [as it does for a
scene](../settings#when-you-delete-a-file-in-cove).

## Move or rename the file of a movie

:::warning[Keep other videos out of the folder of a movie]

Whisparr takes every video in the folder of a movie for that movie. When you delete the movie with its files in
Whisparr, it deletes the whole folder.

:::

You can move the folder of a movie to another place or another drive. Keep the name that Whisparr gave the folder,
such as _The Paper Kite (2021)_, and Whisparr uses the file there. The new place must be [below a Whisparr root
folder](./change-a-linked-file#move-or-rename-a-file).

Cove unmonitors the movie, and Whisparr does not get the file, in two cases:

- **The new folder has another name**, such as a folder for the studio.
- **Another file in the new folder has the old file name of the movie.** Whisparr would use the wrong file.

To give the file back, move it to a folder with the first name, then monitor the movie again in Whisparr. This works
only while the video has one file in Cove.

## A movie has no studio or performers

They come a while after the file, when Cove next reads Whisparr's history. Cove adds only those that you already have
with the same ID, and creates none.

1. Add the [ID](../troubleshooting#add-an-id) to the studio or performer. Use the one from the source that Whisparr
   reads scenes from.
2. If the movie came before that, add the studio and performers to its video yourself.

## Keep a movie and a scene apart

Do not add the ID of a scene to the video of a movie. Cove still treats the video as a movie, so it does not add that
scene to Whisparr or link the file. The scene stays on the **Missing** tab, and a download of it becomes a video of its
own. The same applies when you merge the video of a movie with the video of a scene, because the video that you keep is
then the movie.

The Research After Scan extension researches videos without an ID, so it can take a movie for one of its scenes. To
keep a movie out, [mark its video as **Organized**](/extensions/research-after-scan/what-it-changes#leave-a-video-out).
