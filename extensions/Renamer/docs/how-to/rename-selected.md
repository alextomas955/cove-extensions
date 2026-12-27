---
id: rename-selected
title: Rename a few items from a list
sidebar_position: 4
description: Select items in a Cove list and rename only those, with a confirmation first.
---

Select items in a Cove list and rename only those, with your saved Renamer settings.

![The Videos list with two items selected and Rename selected in the selection bar.](../img/rename-selected.jpg)

## Rename selected items

1. Open **Videos**, **Images** or **Texts** in Cove.
2. Select the items you want to rename. The selection bar appears above the list.
3. Select **Rename selected**.
4. Read the confirmation. It says how many items will be renamed, shows up to five examples of old
   and new names, and warns about any that will be skipped or moved to another drive.

   ```text
   Rename 2 of 3 selected items?

   ⚠ 1 skipped (needs a required field).

   Examples:
     VID_20210614_183022.mp4  →  2021-06-14 - Harbour Lights.mp4
     clip_0007.mp4  →  2022-03-02 - Morning Market.mp4

   Click OK to rename, or Cancel to stop. You can undo this afterwards.
   ```

5. Select **OK** to rename, or **Cancel** to stop.

The rename runs in the background. Follow it under **Settings → Operations → Jobs**.

## Good to know

- **Audio has no Rename selected button.** Rename audio files with **Rename all files** on the
  Renamer page.
- **The button needs permission to edit the kind, such as `videos.write`.** Without it the button does
  not appear. Select 1,000 or fewer items at a time.
- **A kind you excluded is skipped.** The confirmation says _this kind is excluded in Renamer's
  settings_. To rename it, select **Include** under **Per kind** on the Renamer page.
- **The confirmation uses your saved settings.** Select **Save changes** on the Renamer page first.
- **You can undo this rename from the Renamer page.** See [Undo a rename](./undo).
