---
id: troubleshooting
title: Troubleshooting
sidebar_position: 4
description: What each dry-run badge and rename message means, and what to do about it.
---

Press Ctrl+F (Cmd+F on a Mac) and type the first words of the badge or message you see. If a message tells
you what to do, do that. This page has the badges, and the messages that need more.

## Dry-run badges

A row that will be renamed has no badge, unless its name was adjusted. The headings below are the buttons
above the list.

![A dry run where some rows have a badge, such as Numbered to avoid a clash and Needs a required field.](./img/dry-run.jpg)

### Will change

| Badge                                    | What it means                                                                                                                                                                                                                                                                                             | What to do                                             |
| ---------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------ |
| **Numbered to avoid a clash**            | Another file has that name, or another subtitle has the new name of this video's subtitle. Renamer then adds a number such as `(1)`. It never overwrites a file. If files of two items would get the same new name, a dry run shows both without a number. The rename adds the number to the second file. | Nothing, or add a token that differs, such as `$date`. |
| **Cleaned for the filesystem**           | Renamer removed or replaced characters that a filename cannot have.                                                                                                                                                                                                                                       | Nothing.                                               |
| **Too long to copy across drives** (red) | This file cannot be moved. Renamer first makes a temporary copy on the other drive, and the path of that copy is too long.                                                                                                                                                                                | Shorten the folder template or the filename template.  |

### No change

| Badge                       | What it means                                                                                                                                                                                                                                                      | What to do |
| --------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ---------- |
| **No change needed** (gray) | The file already has the name and folder that your settings give it. A text item that is a subtitle of a video also has this badge, because it moves with the video. An image inside a ZIP file has it too, because Renamer does not change what is in an archive. | Nothing.   |

### Needs attention

These files are skipped. They keep their name and folder.

| Badge                                              | What it means                                                                            | What to do                                                                                                                                                             |
| -------------------------------------------------- | ---------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Needs a required field**                         | A token in **Required fields** is empty.                                                 | Select the current name in the list to open the item. Select **Edit**, the pencil icon, and fill in the field. You can also remove the token from **Required fields**. |
| **Not organized**                                  | **Only rename organized items** is on, and the item is not marked **Organized** in Cove. | Open the item and select **Mark organized**, the check mark icon, or turn off **Only rename organized items**.                                                         |
| **An exclude rule matched**                        | One of your exclude rules covers this item.                                              | Nothing, if you want that. If not, change **Excludes** under **Advanced**.                                                                                             |
| **A regex rule timed out**                         | A regex took too long on this item's folder.                                             | Simplify the regex rules under **Source-path destinations** and **Exclude by source path**.                                                                            |
| **Name conflict**                                  | So many files would get this name that Renamer found no free number.                     | Add a token that differs, such as `$date`.                                                                                                                             |
| **File missing on disk**                           | Cove has a record of a file that is not there.                                           | Find where the file went. Then open **Settings → Operations → Scan & Generate** and select **Run** in the **Scan** box.                                                |
| **File is outside your Cove library**              | The file is not in any of Cove's library paths.                                          | Add its folder under **Settings → Library → Paths & Storage**, or select a library path in **Under**.                                                                  |
| **The rule's destination folder is not available** | The library path in the rule was removed from Cove, or its folder is not there now.      | Connect the drive that holds the folder. If the path was removed from Cove, select another path in **Under** for that rule, or add the folder back in Cove.            |
| **Destination outside its own root**               | The folder template leads out of the destination.                                        | Write only the folders to make, such as `$studio/$year`.                                                                                                               |
| **Path too long**                                  | The full path would be longer than **Full-path max length**.                             | Shorten the folder template or the filename template.                                                                                                                  |
| **Unrecognised status**                            | The page in your browser is older than the installed Renamer.                            | Reload the page.                                                                                                                                                       |

## Rename messages

A message under **Dry run** and **Rename all files** says how a rename from the Renamer page went. It
is red when files failed or a kind stopped early, and amber when Renamer could not read the counts. After **Rename selected** in a list there is no message.
Look for the job under **Settings → Operations → Jobs**. Its last line has the same counts.

| Message                                                                           | What to do                                                                                                                                                                                |
| --------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Rename finished. 412 files renamed, 3 skipped.**                                | Run a dry run to see why files were skipped. If a skipped file has no badge there, see [A file was skipped or failed during the rename](#a-file-was-skipped-or-failed-during-the-rename). |
| **Rename finished. 409 files renamed, 3 skipped, 2 failed. Cove's log says why.** | See [A file was skipped or failed during the rename](#a-file-was-skipped-or-failed-during-the-rename) for the failed files.                                                               |
| **Rename stopped early: not enough free space for Videos.**                       | A move would leave less than 1 GiB free on the other drive. Renamer stopped that kind and continued with the others. Make space, then run the rename again.                               |
| **Rename finished. Couldn't read how many files were renamed; …**                 | Read the line beside **Undo last rename**. If its time is before this rename, nothing was renamed. Run a dry run to see what is left.                                                     |
| **Couldn't confirm the rename: _reason_.**                                        | The rename can still be running. Look under **Settings → Operations → Jobs**. When it has ended, reload the page and read the line beside **Undo last rename**.                           |

Files that were renamed stay renamed. You can [undo](./how-to/undo) them.

### A file was skipped or failed during the rename

A dry run cannot show these causes. Cove's log gives the reason for each file, under
**Settings → System Info → Logs**.

| Cause                                                                                    | What to do                                                                                                                                   |
| ---------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------- |
| Another program had the file open, or wrote to it while Renamer copied it.               | Close that program or let it finish, then rename again.                                                                                      |
| Cove may not write to the new folder, or may not move the file.                          | Nothing is left in the new folder. See [Cove may not change your files](#cove-may-not-change-your-files).                                    |
| The copy on the other drive did not match the original. The original stays where it was. | Check the other drive before you try again.                                                                                                  |
| The other drive would have less than 1 GiB free after the copy.                          | Make space on that drive, then rename again.                                                                                                 |
| Cove was stopped during the rename. No file is left half-written.                        | Rename again. After a crash or a power loss, see [Cove stopped suddenly during a rename](#cove-stopped-suddenly-during-a-rename).            |
| The rename of a file failed part of the way, and Renamer put the file back.              | Rename again. If the log says _rollback INCOMPLETE_ or _did NOT return to its old path_, first look for the file in its old and new folders. |

### Cove may not change your files

The log says _permission denied_ or _Read-only file system_. Renamer needs write access to the folder a file is in
and to the folder it goes to. Give the account that Cove runs as that access, then rename again.

In Docker:

- Make sure the library mount in Cove's compose file does not end in `:ro`, which makes it read-only.
- The `cove-app` image runs as user and group `1655`, and does not read `PUID` or `PGID`. Run it as the user that
  owns your library:
  1. Run `ls -ln` on the folder that holds your library. The third and fourth columns are its user and group.
  2. Stop Cove. In the folder of its compose file, make those numbers the owner of Cove's own folders. For
     `1000` and `1000`, and a service with the name `cove`:
     `docker compose run --rm --no-deps --user root --entrypoint chown cove -R 1000:1000 /config /generated /cache /backups`
  3. In Cove's service in the compose file, add the same numbers: `user: "1000:1000"`.
  4. Start Cove. An extension that installs Python tools in the image can then no longer do so.
- The all-in-one image, `ghcr.io/yourcove/cove`, runs as root. Do not set `user:` on it, because its database then
  does not start.

### Rename selected fails for a large selection

One selection holds at most 1,000 items. Select 1,000 or fewer, or use **Rename all files**.

### Rename selected says "this kind is excluded in Renamer's settings"

You excluded all videos, all images or all text documents, so Renamer skips every item you selected. To
rename them, open the Renamer page and find **Per kind** under **Where files go**. Select **Include** on
the row for that kind, then **Save changes**. A dry run leaves out an excluded kind and shows no badge.

### Two records point at the same file

If two items in Cove have the same file, Renamer renames neither. The message counts them as skipped, and
Cove's log gives the path. Remove the duplicate item in Cove, but keep its file. Then rename again.

### The old file is still there after a move to another drive

The rename is done. Renamer copied and checked the file, but could not delete the original. Another
program probably had it open. Check that the new file is there, then delete the old one yourself.

### A resolution label in the title is gone

If a title ends with a label such as `[1080p]` and your template has `$resolution` or `$height`, Renamer
leaves out the label from the title. The name then has it only once.

## Undo

| Message                                                                                               | What to do                                                                                                          |
| ----------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------- |
| **Undo finished with problems: _N_ files couldn't be moved back (_reason_). The rest were restored.** | Fix the reason, then select **Undo last rename** again. It moves only the files that are left.                      |
| **Couldn't undo: _reason_. Nothing was changed.**                                                     | Fix the reason, then try again.                                                                                     |
| **Couldn't confirm the undo: _reason_.**                                                              | Some files can be back already. Reload the page and read the line beside **Undo last rename** before you try again. |

These are common reasons:

- **original directory no longer exists**: the old folder was deleted, or its drive is not connected. Make
  the folder again or connect the drive, then undo again. **Delete the source folder when a move leaves
  it empty** can be the cause.
- **old location is occupied on disk or in the database**: another file has the old name. Move or rename
  that file, then undo again.
- **the renamed file is no longer in the library**: Cove has no record of the file, so Renamer cannot move
  it back.

### Only some files came back

The line at the bottom of the page shows what is left, such as _37 of 500 restored · 463 remaining_.
Select **Undo last rename** again to move the rest. Files that can never go back are counted as _could
not be restored_.

### A sidecar file stayed behind

The message calls it a companion file, and gives the reason. The main file is back at its old name. Move
the sidecar file yourself.

### Cove stopped suddenly during a rename

This is about a power loss, a crash or a killed container. A normal stop of Cove leaves nothing behind.

- The few files that were moving at that moment can have their new names while Cove still has the old ones.
  Cove then shows those items with a missing file.
- Up to 500 of the last renamed files can be missing from the undo.
- A move to another drive can leave an unfinished copy. Its name ends in `.rnm` and 8 more characters, such
  as `My Film.mkv.rnm1a2b3c4d`. The original file is still there, or the finished one.

Do this:

1. Open **Settings → Operations → Scan & Generate** and select **Run** in the **Scan** box. Cove finds most
   of the moved files again.
2. Run a dry run on the Renamer page. Look under **Needs attention** for **File missing on disk**.
3. For each of those items, look for its file under the new name. The scan can have added that file as a new
   item without a title and tags. Remove the new item in Cove, but keep its file. Then give the file its old
   name back, which the dry run shows, and scan again.
4. Delete the files that end in `.rnm` and 8 characters. Do this only when no rename is running.

### Renamer was updated or installed again

The undo is still there, unless you updated from Renamer 0.3.0 or older. Newer versions cannot read the
undo record that those versions saved.

## Settings page

### Save changes is unavailable after an upgrade

The page can say that your tag, performer or destination rules wait for a one-time conversion. Restart
Cove, then reload the page.

The conversion of destinations also needs a library path in Cove. If you have none, add one first.

### Couldn't re-read your saved settings

The page still shows your settings and the changes you have not saved. Copy any change you want to keep.
Then fix the reason in the notice and reload the page.

### Dry run and Rename all files show different results

A dry run also uses the changes you have not saved. **Rename all files** uses only saved settings. Select
**Save changes** first.

### The totals are different from what I expected

The totals cover only the items your account may see. They can be lower than the size of the library.
