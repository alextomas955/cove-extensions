---
id: rename-selected
title: Rename a few items from a list
sidebar_position: 4
description: Select items in a Cove list and rename only those, with a confirmation first.
---

You can rename only the items you select in a Cove list. Renamer uses the settings you saved on its page.

## Rename selected items

1. Open **Videos**, **Images** or **Texts** in Cove.
2. Move the pointer over a card and select the checkbox in its top left corner.
   Do the same for each item you want.
3. A bar appears above the list. Near its right end, select **Rename selected**. A dialog then asks
   you to confirm.

   ![Selecting the checkboxes of two videos, then Rename selected near the right end of the bar above them.](../img/rename-selected.webp)

4. Read the confirmation. It says which items are skipped or move to another drive, and lists up to five
   old and new names.

   ```text
   Rename 2 of 3 selected items?

   ⚠ 1 skipped (a required field is empty).

   Files:
   VID_20210614_183022.mp4
   → 2021-06-14 - Harbour Lights.mp4
   clip_0007.mp4
   → 2022-03-02 - Morning Market.mp4

   You can undo this for 7 days.
   ```

5. Select **Rename**, or **Cancel** to stop.

The list looks the same as before, because it shows titles and not filenames. To see how the rename goes,
open **Settings → Operations → Jobs** and look for _[Renamer] Rename selected_. When it says _completed_, its
last line says how many files were renamed, and how many were skipped or failed.

## See the new filename

Open the video, then select the **File Info** tab. It is the sheet of paper in the column of icons at the
left. **Path** shows the folder and the filename.

![The File Info tab of Harbour Lights. Path shows a studio folder, a year folder and the new filename.](../img/file-info-path.jpg)

## Good to know

- **Audio has no Rename selected button.** Rename audio files with **Rename all files** on the
  Renamer page.
- **The button needs permission to edit the kind, such as `videos.write`.** Without it the button does
  not appear. Select 1,000 or fewer items at a time.
- **If you never saved any settings, Renamer uses its default pattern.** It is
  `{$date - }$title{ [$resolution]}`, and files stay in their folder.
- **You can undo this rename from the Renamer page.** See [Undo a rename](./undo).
