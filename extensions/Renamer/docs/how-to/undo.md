---
id: undo
title: Undo a rename
sidebar_position: 3
description: Put the files from your last rename back to their old names and folders.
---

You can put the files from your last rename back to their old names and folders for 7 days. After that, the
page says _undo expired_ and the button is gone.

## Undo the last rename

1. Open **Settings → Extensions → Renamer**. **Settings** is the gear icon at the top right of Cove.
2. Scroll down to **Run & automation**.
3. Read the line about your last rename: how many files, how long ago, and the last day you can undo it.
   Then select **Undo last rename**.
4. Check the number of files in the confirmation, then select **Undo _N_ renames**.

![In the Run and automation card, Undo last rename and then Undo 6 renames move 6 files back.](../img/undo-rename.webp)

A green line says how many files moved back. Renamer also updates the paths in Cove, and moves back the
sidecar files that moved with an item, such as an `.srt` subtitle with the same name.

An undo cannot be undone. To get the new names back, rename the files again.

If the page says _No rename to undo._, everything is undone already, or nothing was renamed yet.

## Good to know

- **One undo covers a whole rename.** If **Rename all files** renamed videos and images, one undo puts
  them all back. Your account needs [permission for every kind in that
  rename](../settings#who-can-use-renamer).
- **Everyone on your Cove shares one undo.** It takes the most recent rename that anyone made. If other
  people use your Cove, read the line beside the button first.
- **You can undo older renames too.** Undo takes the newest one first, so undo the newer ones before it.
- **You can undo while auto-rename is on.** The files keep their old names until the next change to the
  item. To keep an old name for good, change the item's metadata or your settings, or turn off
  [auto-rename](./rename-automatically).
- **Undo does not remove titles.** If Renamer used a filename as an item's title, that title stays in
  Cove.

If a file cannot go back, for example because its drive is not connected, see
[Troubleshooting](../troubleshooting#undo).
