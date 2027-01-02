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

1. Open **Settings → Extensions → Renamer**. **Settings** is the gear icon at the top right of Cove.
2. Scroll down to **Where files go**, in the first card.
3. In **Folder template**, type the folders you want, separated by `/`. For example, `$studio/$year`.
   The gray text in the empty box is only an example. **Live preview** then shows the folders between
   the old and the new name. [Naming templates](../templates#token-reference) lists every token you can use.
4. Leave **Library path** as it is to keep each file inside the library path it is in now. A library path
   is a folder where Cove looks for your files. To gather everything in one library path, select it there.
5. Select **Save changes** in the bar at the bottom of the window.

   ![Scrolling to Where files go, typing $studio/$year and saving. The preview shows a studio and year folder.](../img/set-folder-template.webp)

6. Under **Run & automation**, select **Dry run** and check the destination of each file.
7. Select **Rename _N_ files** to move and rename the files.

## Good to know

- **An empty token drops its folder level.** An item with no studio goes straight into its `$year`
  folder.
- **You can only choose a folder that is a library path in Cove.** To use another folder, first add it
  under **Settings → Library → Paths & Storage**.
- **Each kind can have its own folder.** Under **Per kind**, select **Own folder** on the row for
  videos, images, audio or text documents. Select **Exclude** to leave a kind out.
- **Upper and lower case do not make a new folder on Windows and macOS.** When the folder `vixen` is
  there, a file for `VIXEN` goes into it, and the folder keeps its name.
- **A rule can replace the folder template.** To send one studio or tag somewhere else, see
  [Send a studio or tag to its own folder](./route-by-studio-or-tag).
