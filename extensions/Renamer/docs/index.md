---
id: index
title: Renamer
slug: /
sidebar_position: 1
description: Rename your Cove library to a naming pattern you choose, file it into folders, preview every change first, and undo it afterwards.
---

Renamer gives the files in your Cove library tidy, consistent names built from the metadata Cove
already has. It can also sort them into folders, such as one folder per studio and year.

![The Renamer settings page, with the filename template on the left and a live preview of the new names on the right.](./img/settings-overview.jpg)

## What it does

```text
Before                              After
/data/                              /data/
├── VID_20210614_183022.mp4         ├── Northwind Films/
├── clip_0007.mp4                   │   ├── 2021/2021-06-14 - Harbour Lights.mp4
├── final_final_v2.mp4              │   └── 2022/2022-03-02 - Morning Market.mp4
└── untitled-4.mp4                  └── Blue Harbor Studio/
                                        ├── 2019/2019-11-23 - The Long Walk Home.mp4
                                        └── 2023/2023-08-09 - City at Night.mp4
```

- **Names come from your metadata.** Select a preset or write a template. The names above come from
  the filename template `{$date - }$title` and the folder template `$studio/$year`.
- **You see every change first.** A dry run lists each old name, new name and destination.
- **Cove knows the new names.** The file and its record in Cove change together.
- **You can undo the last rename.** This works for 7 days.

Renamer works on videos, images, audio files and text documents.

## Where to start

- **New to Renamer?** Follow the [Quick start](./renamer/quick-start). It takes about five minutes.
- **Do you want something specific?** The how-to guides cover
  [sorting files into folders](./renamer/how-to/sort-into-folders),
  [sending a studio or tag to its own folder](./renamer/how-to/route-by-studio-or-tag),
  [choosing which files get renamed](./renamer/how-to/choose-what-gets-renamed),
  [renaming a few items from a list](./renamer/how-to/rename-selected),
  [renaming automatically](./renamer/how-to/rename-automatically) and
  [undoing a rename](./renamer/how-to/undo).
- **Does something look wrong?** See [Troubleshooting](./renamer/troubleshooting).
- **Do you need a detail?** The [Naming templates](./renamer/templates) and
  [Settings reference](./renamer/settings) pages list every token and every setting.

## What you need

- Cove 1.9.0 or later.
- A Cove account with these permissions:
  - To open the Renamer page and change its settings: `extensions.configure`.
  - To preview a kind: `videos.read`, `images.read`, `audios.read` or `texts.read`.
  - To rename a kind and undo it: `videos.write`, `images.write`, `audios.write` or `texts.write`.
