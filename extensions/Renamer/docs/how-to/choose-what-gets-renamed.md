---
id: choose-what-gets-renamed
title: Choose which files get renamed
sidebar_position: 3
description: Leave out a kind of item, unorganized items, items missing a field, or items with a given tag, studio or folder.
---

By default, Renamer renames every item that has a title or a filename. These options leave some items
out. After each change, run a **Dry run** to see the result, then select **Close** and **Save
changes**.

## Leave out a whole kind

Under **Where files go**, find **Per kind**. Select **Exclude** on the row for videos, images, audio or
text documents. The dry run and **Rename all files** then leave that kind out. Select **Include** to
bring it back.

## Rename only organized items

Under **What gets renamed**, turn on **Only rename organized items**. Items whose **Organized** flag is
off in Cove are skipped. In a dry run these rows say **Needs a required field**.

![The What gets renamed card, with Only rename organized items, Use filename as title when none is set, and Required fields.](../img/what-gets-renamed.jpg)

## Skip items that are missing a field

**Required fields** lists tokens that must have a value. An item missing any of them is skipped, and
its dry-run row says **Needs a required field**. The default is `title`.

To add one, type in the box under **Required fields** and select a token from the list. Select **×** on
a token to remove it.

## Skip a tag or a studio

1. Under **Advanced**, open **Excludes**.
2. Under **Exclude by tag** or **Exclude by studio**, select the tags or studios to skip.
3. Run a dry run. The files say **An exclude rule matched**. Then select **Close** and **Save
   changes**.

![The Excludes panel under Advanced, with Exclude by tag, Exclude by studio and Exclude by source path.](../img/excludes.jpg)

If you exclude a studio, its sub-studios are excluded too.

## Skip a folder

1. Under **Advanced**, open **Excludes**.
2. Under **Exclude by source path**, select **Add exclude rule**.
3. In **Source path**, type the folder's full path with `/` between folders, such as `/data/private`.
   This covers only the files directly in that folder.
4. To cover its subfolders too, turn on **Match as a regex** and type `^/data/private(/|$)`.
5. Run a dry run. The files say **An exclude rule matched**. Then select **Close** and **Save
   changes**.

If an item has several files, Renamer checks only the folder of its first file and skips or renames them
all. A second file in `/data/private` can still be renamed when the first file is somewhere else.

## Good to know

- **Excludes come before every other rule.** A routing rule cannot bring an excluded item back.
- **An item with no title gets one from its filename.** Renamer saves that title in Cove, and an undo
  does not remove it. To skip these items instead, turn off **Use filename as title when none is
  set**.
- **You can also rename only the items you select.** See
  [Rename a few items from a list](./rename-selected).
