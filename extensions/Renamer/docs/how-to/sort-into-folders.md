---
id: sort-into-folders
title: Sort files into folders
sidebar_position: 1
description: Move each file into a folder built from its metadata, such as one folder per studio and year.
---

A folder template moves each file into folders built from its metadata when it is renamed.

```text
Filename template: {$date - }$title
Folder template:   $studio/$year

/data/VID_20210614_183022.mp4   →   /data/Northwind Films/2021/2021-06-14 - Harbour Lights.mp4
/data/final_final_v2.mp4        →   /data/Blue Harbor Studio/2019/2019-11-23 - The Long Walk Home.mp4
```

## Set a folder template

1. On the Renamer page, go to **Where files go**.
2. In **Folder template**, type the folders you want, separated by `/`. For example, `$studio/$year`.
   [Naming templates](../templates#token-reference) lists every token you can use.
3. Leave **Under** set to _(the file's own library path)_ to keep each file inside the library path
   it is in now. To gather everything under one library path instead, select that path in **Under**.
4. Under **Run & automation**, select **Dry run** and check the **Destination** column.
5. Select **Close**, then **Save changes**. The files move at the next rename.

![The Where files go section with a folder template of $studio/$year, and the Per kind list below it.](../img/where-files-go.jpg)

## Good to know

- **A blank folder template renames files where they are.** Nothing moves between folders.
- **An empty token drops its folder level.** An item with no studio goes straight into its `$year`
  folder.
- **Under lists only Cove's library paths.** To use another folder, first add it under
  **Settings → Library → Paths & Storage**.
- **Each kind can have its own folder.** Under **Per kind**, select **Own folder** on the row for
  videos, images, audio or text documents. Select **Exclude** to leave a kind out.
- **A rule can replace the folder template.** To send one studio or tag somewhere else, see
  [Send a studio or tag to its own folder](./route-by-studio-or-tag).
