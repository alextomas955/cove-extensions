---
id: index
title: Renamer
slug: /
sidebar_position: 1
description: Rename your Cove library to a naming pattern you choose, file it into folders, preview every change first, and undo a rename for 7 days.
---

Renamer gives the files in your Cove library tidy names. It works on videos, images, audio files and
text documents. It builds each name from the item's metadata: the title, date, studio, performers and
tags that you see in Cove. It can also sort files into folders, such as one folder per studio and year.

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

- **You choose the pattern.** Select a ready-made pattern or write your own, called a template. In a
  template, a word with `$`, such as `$title`, is a token. Renamer replaces it with the item's own
  title. The names above come from the filename template `{$date - }$title` and the folder template
  `$studio/$year`.
- **You see every change first.** A dry run lists each old name, new name and destination.
- **Cove knows the new names.** The file and its record in Cove change together.
- **You can undo a rename for 7 days.** Undo starts with the newest rename.

## Where to start

- **New to Renamer?** Follow the [Quick start](./renamer/quick-start). It takes about five minutes.
- **Do you want one thing done?** See [Sort files into folders](./renamer/how-to/sort-into-folders),
  [Rename a few items from a list](./renamer/how-to/rename-selected) or
  [Undo a rename](./renamer/how-to/undo). The menu lists the other guides.
- **Does something look wrong?** See [Troubleshooting](./renamer/troubleshooting).
- **Do you need a detail?** The [Naming templates](./renamer/templates) and
  [Settings reference](./renamer/settings) pages list every token and every setting.

## What you need

- Cove 1.9.0 or later.
- A Cove account that may change settings and edit your items. If you set up this Cove yourself, your
  account can do everything. Any other account needs these permissions:
  - For everything on the Renamer page, for a preview and for an undo: `files.read`. These show full paths,
    and Cove hides paths from an account without this permission.
  - To open the Renamer page and change its settings: `extensions.configure`.
  - To preview a kind: `videos.read`, `images.read`, `audios.read` or `texts.read`.
  - To rename a kind: `videos.write`, `images.write`, `audios.write` or `texts.write`.
  - To undo a rename: both permissions, for each kind in that rename.

  **Rename selected** starts with a preview, so it needs `files.read` too.
