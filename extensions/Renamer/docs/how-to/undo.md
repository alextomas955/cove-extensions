---
id: undo
title: Undo a rename
sidebar_position: 6
description: Put the files from your last rename back to their old names and folders.
---

Put the files from your last rename back. You can do this for 7 days. After that, the page says _undo
expired_ and the button is gone.

## Undo the last rename

1. Go to the bottom of the Renamer page. It shows your last rename: how many items, how long ago, and
   the last day you can undo it.
2. Select **Undo last rename**.

   ![The bottom of the Renamer page, showing the last rename and the Undo last rename button.](../img/undo-footer.jpg)

3. Check the number of files in the confirmation, then select **Undo _N_ renames**.

   ![The Undo last rename confirmation, which says how many files it will move back.](../img/undo-confirm.jpg)

Renamer moves the files back to their old names and folders, and updates Cove to match. Sidecar files
that moved with an item, such as an `.srt` subtitle with the same name, come back too.

![The result of an undo: 6 files moved back to their original names.](../img/undo-done.jpg)

An undo cannot be undone. To get the new names back, rename the files again.

The **Undo** link in the message after a rename takes you to the same place.

## Good to know

- **One undo covers a whole run.** If **Rename all files** renamed videos and images, one undo puts
  them all back. You need permission to edit every kind in that run, such as `videos.write`.
- **Everyone on your Cove shares one undo.** It takes the most recent rename that anyone made. If other
  people use your Cove, read the line beside the button first.
- **Undo takes the most recent rename first.** To undo an older one, undo the newer ones before it.
- **A file that cannot go back yet stays in the list.** Another file can have the old name, or a drive
  can be unplugged. Fix that, then select **Undo last rename** again.
- **Undo does not remove titles.** If Renamer used a filename as an item's title, that title stays in
  Cove.

For the rare cases where undo cannot put everything back, see
[Troubleshooting](../troubleshooting#undo).
