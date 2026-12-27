---
id: choose-what-gets-renamed
title: Choose which files get renamed
sidebar_position: 3
description: Leave out a kind of item, unorganized items, items missing a field, or items with a given tag, studio or folder.
---

By default, Renamer renames every item that has a title or a filename. These options leave some items
out. To rename only a few items that you select yourself, see
[Rename a few items from a list](./rename-selected).

The options are on the Renamer page: open **Settings → Extensions → Renamer**. **Settings** is the gear
icon at the top right of Cove. After each change, select **Save changes** in the bar at the bottom of the
window. To see the result, select **Dry run** under **Run & automation**.

## Leave out a whole kind

In the first card, under **Where files go**, find **Per kind**. Select **Exclude** on the row for videos,
images, audio or text documents. The dry run and **Rename all files** then leave that kind out. Select
**Include** to bring it back.

## Rename only organized items

**Organized** is Cove's own mark for an item you have finished. To set it, open the item and select the
check mark button near the stars. It turns green.

![Opening a video from the Videos page and selecting the check mark button, which turns green.](../img/mark-organized.webp)

To skip every item without the mark, go to **What gets renamed**, the second card on the Renamer page, and
turn on **Only rename organized items**. In a dry run the skipped items say **Not organized**.

![The What gets renamed card, with Only rename organized items, Use filename as title when none is set, and Required fields.](../img/what-gets-renamed.jpg)

## Skip items that are missing a field

**Required fields** lists tokens that must have a value. A token is Renamer's name for one detail of an
item, such as `title`, `studio` or `date`. An item missing a required one is skipped, and its dry-run row
says **Needs a required field**. The default is `title`.

To add one, type in the box under **Required fields** and select a token from the list. Select **×** on
a token to remove it.

## Skip a tag or a studio

1. Scroll down to **Advanced**, the last card, and select **Excludes** to open it.
2. Under **Exclude by tag** or **Exclude by studio**, start typing a name and select it from the list.
3. Select **Save changes**.

![Scrolling to Advanced, opening Excludes, selecting Blue Harbor Studio under Exclude by studio and saving.](../img/exclude-studio.webp)

In a dry run the skipped files say **An exclude rule matched**. If you exclude a studio, its sub-studios
are excluded too.

## Skip a folder

1. Under **Advanced**, select **Excludes**.
2. Under **Exclude by source path**, select **Add exclude rule**.
3. In **Source path**, type the folder's full path with `/` between folders, such as `/data/private`.
   This covers only the files directly in that folder.
4. To cover its subfolders too, turn on **Match as a regex** (a search pattern) and type
   `^/data/private(/|$)`, with your own path in the middle.
5. Select **Save changes**.

## Good to know

- **Excludes come before every other rule.** A routing rule cannot bring an excluded item back.
- **An item with no title gets one from its filename.** Renamer saves that title in Cove, and an undo
  does not remove it. To skip these items instead, turn off **Use filename as title when none is
  set**.
