---
id: undo
title: Undo a rename
sidebar_position: 6
description: Put the files from your last rename back to their old names and folders.
---

Put the files from your last rename back. You can do this for 7 days. After that, the page says _undo
expired_ and the button is gone.

## Undo the last rename

1. Open **Settings → Extensions → Renamer**. **Settings** is the gear icon at the top right of Cove.
2. Scroll to the bottom of the page. If the message about your rename has an **Undo last rename** link,
   select it to go there directly.
3. Read the line about your last rename: how many items, how long ago, and the last day you can undo it.
   Then select **Undo last rename**.
4. Check the number of files in the confirmation, then select **Undo _N_ renames**.

![Undo last rename in the green message leads to the bottom of the page. Undo last rename and Undo 6 renames move 6 files back.](../img/undo-rename.webp)

A green line at the bottom says how many files moved back. The older _Rename finished_ message stays until
you reload the page.

If the page says _No rename to undo._, there is nothing to put back: everything is undone,
or nothing was renamed yet.

Renamer moves the files back to their old names and folders, and updates Cove to match. Sidecar files
that moved with an item, such as an `.srt` subtitle with the same name, come back too.

An undo cannot be undone. To get the new names back, rename the files again.

## Good to know

- **One undo covers a whole run.** If **Rename all files** renamed videos and images, one undo puts
  them all back. You need permission to see and edit every kind in that run, such as `videos.read` and
  `videos.write`. You also need [the permissions for the Renamer page](../settings#who-can-use-renamer).
- **Everyone on your Cove shares one undo.** It takes the most recent rename that anyone made. If other
  people use your Cove, read the line beside the button first.
- **You can undo older renames too.** Undo takes the newest one first, so undo the newer ones before it.
- **A file that cannot go back yet stays in the list.** Another file can have the old name, or a drive
  can be unplugged. Fix that, then select **Undo last rename** again.
- **You can undo while auto-rename is on.** The files keep their old names until the next change to the
  item. To keep an old name for good, change the item's metadata or your settings, or turn off
  [auto-rename](./rename-automatically).
- **Undo does not remove titles.** If Renamer used a filename as an item's title, that title stays in
  Cove.

For the rare cases where undo cannot put everything back, see
[Troubleshooting](../troubleshooting#undo).
