---
id: index
title: Whisparr Sync
slug: /
sidebar_position: 1
description: Use Whisparr from inside Cove. Monitor studios, performers and scenes, find missing scenes, and get the downloads into your library.
---

Whisparr Sync connects Cove to Whisparr v5, so that you can use Whisparr from inside Cove. Monitor
studios, performers and scenes, find the scenes you are missing, and get the downloads added to your
library. It handles scenes only, not JAV or feature movies.

![The Missing tab of a studio, listing scenes Whisparr has and the library does not, each with its state and buttons to monitor, search for and exclude it.](./img/missing-scenes.jpg)

## What it does

- **You control Whisparr from Cove.** Monitor a studio, a performer or one scene, search for scenes, or
  exclude them.
- **You see what you are missing.** A **Missing** tab on each studio and performer page lists the
  scenes Whisparr has and you do not.
- **Downloads arrive by themselves.** When Whisparr imports a file, Cove adds it to your library with
  its details.
- **You can watch the queue from Cove's home page.** A
  [dashboard widget](./whisparr-sync/how-to/show-status-on-cards#show-the-queue-on-your-dashboard) shows
  Whisparr's download queue and the last import.
- **Whisparr knows what you have.** Your own files stay where they are. None are moved, copied or
  renamed.
- **Whisparr knows what you deleted.** When you delete a video whose file Cove linked or imported from
  Whisparr, Cove [unmonitors its scene
  there](./whisparr-sync/settings#when-you-delete-a-file-in-cove), so Whisparr does not download it again.

## Words used here

| Word            | What it means                                                                                     |
| --------------- | ------------------------------------------------------------------------------------------------- |
| Scene           | What Cove calls a video. Whisparr and StashDB call it a scene.                                    |
| StashDB ID      | The code that says which scene a video is. Cove and Whisparr match by it. ThePornDB has IDs too.  |
| Monitor         | Whisparr downloads the scene by itself when an indexer offers it.                                 |
| Search          | Whisparr looks for the scene now, and downloads it if it finds it.                                |
| Indexer         | A site that Whisparr searches for downloads.                                                      |
| Root folder     | The folder where Whisparr keeps its files.                                                        |
| Library path    | A folder that Cove scans. The list is in Cove, under **Settings → Library → Paths & Storage**.    |
| Quality profile | The file qualities that Whisparr accepts.                                                         |
| Exclusion list  | The scenes that Whisparr must not add.                                                            |
| Import webhook  | The message Whisparr sends to Cove when a download is finished. Whisparr Sync sets it up for you. |

## What can download

Only two things download: a **search**, and a scene that is **monitored**. If you monitor all scenes of
a studio, that includes the older ones. Adding scenes, linking files and showing status download
nothing.

## Where to start

- **New to Whisparr Sync?** Follow the [Quick start](./whisparr-sync/quick-start).
- **Do you want something specific?** The how-to guides cover
  [getting the scenes you are missing](./whisparr-sync/how-to/get-missing-scenes),
  [monitoring a studio or performer](./whisparr-sync/how-to/monitor-studio-or-performer),
  [controlling one or more scenes](./whisparr-sync/how-to/control-scenes),
  [linking the files you have](./whisparr-sync/how-to/link-your-files),
  [using it with Renamer](./whisparr-sync/how-to/use-with-renamer) and
  [showing Whisparr status on cards](./whisparr-sync/how-to/show-status-on-cards).
- **Does something look wrong?** See [Troubleshooting](./whisparr-sync/troubleshooting).
- **Do you need a detail?** The [Settings reference](./whisparr-sync/settings) lists every setting.

## What you need

- Cove 1.9.0 or later.
- Whisparr v5. Older versions do not work. To download, it needs an indexer and a download client.
- A StashDB or ThePornDB account with an API key.
- An ID on each of your videos, studios and performers. A video with no ID is skipped and can [show as
  missing](./whisparr-sync/troubleshooting#videos-with-no-id).

The [Quick start](./whisparr-sync/quick-start#before-you-start) lists the rest.
