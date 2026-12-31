---
id: folders-and-names
title: Choose folders and file names
sidebar_position: 7
description: Where downloads go, who names them, and how to keep your torrents working with your own folder structure.
---

Keep your files in the folders you like, with or without the [Renamer extension](/extensions/renamer).

:::warning[Keep the download folder out of Cove's library]

If Cove scans the folder of your torrent client, Renamer can move a file that the torrent still needs. The client
then downloads the file again. See [Keep the download folder out of Cove's
scan](#keep-the-download-folder-out-of-coves-scan).

:::

## What happens to a download

1. **Your download client saves the file.** The folder is a setting of the client, such as the save path of a
   category in qBittorrent. Whisparr gives the client a category and no folder. Prowlarr has no part in this.
2. **Whisparr puts the file in its root folder**, in the folder that its **Scene Folder Format** gives. A torrent
   that still seeds keeps its own file. With **Use Hardlinks instead of Copy** on, the two files take the space
   of one while both folders are on the same drive. On two drives, Whisparr makes a copy.
3. **Cove adds that file to your library.**
4. **Renamer renames or moves it**, if you use Renamer. Whisparr then uses the file at its new place, and the
   torrent still seeds from its own.

## Who names and sorts your files

| You use                             | The file name             | The folder                                        |
| ----------------------------------- | ------------------------- | ------------------------------------------------- |
| Whisparr with **Rename Scenes** off | The name of the release   | Whisparr's **Scene Folder Format**                |
| Whisparr with **Rename Scenes** on  | **Standard Scene Format** | Whisparr's **Scene Folder Format**                |
| [Renamer](./use-with-renamer)       | Renamer's template        | Renamer's folder template, or the folder it is in |

Two rules of Whisparr limit the formats:

- **Scene Folder Format** must have the studio in it, such as `scenes/{Studio CleanTitle}`.
- **Standard Scene Format** must have `{Release Date}` or `{Scene ForeignId}` in it when scenes share a folder. The
  button **Use one folder per studio** on the [setup check](../settings#setup-check) adds the date if both are
  missing.

## Use your own folder structure

You can sort by performer or year, or keep everything in one folder. Whisparr cannot do that, because of the first
rule above. Let Renamer move each file after the download:

1. [Set a folder template in Renamer](/extensions/renamer/how-to/sort-into-folders). For one folder, type its name,
   such as `all videos`.
2. [Rename each download automatically](./use-with-renamer#rename-each-download-automatically).

Every file must be in a folder below a Whisparr root folder, and not directly in the root folder. Otherwise
Whisparr cannot use it, and Cove unmonitors the scene.

## Keep the download folder out of Cove's scan

The best place is outside every Cove library path, on the same drive. For example, `/data/torrents` for the client
and `/data/media` for the library.

If the download folder must stay inside a library path:

1. In Cove, go to **Settings → Library → Scanning & Assets**.
2. In **Exclude patterns**, add a line for the folder, such as `**/torrents/**`.
3. Select **Save Settings**.

Do the same for the folder in **Recycling Bin** in Whisparr's **Settings → Media Management**, if you set one.
Otherwise a scan adds the files that Whisparr deleted to your library again.
