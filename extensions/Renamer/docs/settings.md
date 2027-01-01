---
id: settings
title: Settings reference
sidebar_position: 6
description: Every Renamer setting, what it does and its default, in the order of the page.
---

This page lists every setting under **Settings → Extensions → Renamer**. **Settings** is the gear icon at
the top right of Cove. The cards on the page are, from top to bottom: **Filename & folder**, **What gets
renamed**, **Run & automation**, **Token settings**, **Destination routing** and **Advanced**. The line
with **Undo last rename** is below them.

After a change, a bar with **Save changes** and **Discard** shows at the bottom of the window. A change
counts only after you select **Save changes**. **Discard** takes back the changes you have not saved.

## Select a studio, tag or performer

Type in the search box, then select a match. Select **×** to remove one. If you rename one in Cove, its
rules keep working. To use a new studio, tag or performer, add it in Cove first.

## Filename & folder

### Filename

![The Filename section, with the preset buttons, the filename template and the token list.](./img/filename.jpg)

| Setting               | What it does                                                            | Default                            |
| --------------------- | ----------------------------------------------------------------------- | ---------------------------------- |
| **Filename template** | The pattern for each new filename. See [Naming templates](./templates). | `{$date - }$title{ [$resolution]}` |

A button under **Presets** replaces the filename template. The **Live preview** shows the result on
sample files.

Select a token in the list to add it to the template field that had the cursor last. That can also be the
folder template of a kind or a rule. A colored token is already in one of your templates.

### Where files go

![The Where files go section, with Under, Folder template and the Per kind list.](./img/where-files-go.jpg)

This is the destination of an item that matches no rule.

| Setting             | What it does                                                                             | Default                         | Valid values                                |
| ------------------- | ---------------------------------------------------------------------------------------- | ------------------------------- | ------------------------------------------- |
| **Under**           | The library path that the folders are made in.                                           | _(the file's own library path)_ | That option, or one of Cove's library paths |
| **Folder template** | The folders to make in that library path. Leave it empty to rename files where they are. | _(empty)_                       | Text and tokens, with `/` between folders   |

A library path is a folder that Cove looks in for files. The gray text in an empty **Folder template** is
only an example.

- With _(the file's own library path)_, a file stays inside the library path it is in now. A file outside
  every library path is skipped.
- With a library path in **Under** and an empty **Folder template**, the files go directly into that
  library path.
- If you remove a library path from Cove, the rules that use it stop and their files are skipped. Select
  another path in **Under**, or add the folder back in Cove.

### Per kind

One row each for **Videos**, **Images**, **Audio** and **Text documents**. A new row says _Follows the
default_.

| Button          | What it does                                                            |
| --------------- | ----------------------------------------------------------------------- |
| **Own folder**  | Gives the kind its own destination.                                     |
| **Use default** | Removes that destination. It is unavailable while the kind is excluded. |
| **Exclude**     | Stops all renames of that kind. The row then says _Not renamed_.        |
| **Include**     | Renames the kind again, with the folder it had before.                  |

A routing rule wins over the kind's own folder.

## What gets renamed

![The What gets renamed card.](./img/what-gets-renamed.jpg)

| Setting                                    | What it does                                                                                                                  | Default |
| ------------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------- | ------- |
| **Only rename organized items**            | Skips items that are not marked **Organized** in Cove. An [unorganized destination](#unorganized-destination) turns this off. | Off     |
| **Use filename as title when none is set** | Uses the item's first filename, without its extension, as the title. Renamer saves that title in Cove.                        | On      |
| **Required fields**                        | Tokens that must have a value. An item missing one is skipped. Empty means no check.                                          | `title` |

**Use filename as title when none is set** is the only setting that changes metadata. It never replaces a
title that is there. An undo does not remove the saved title. When it is off, an item with no title is
skipped, because `title` is a required field.

## Run & automation

![The Run & automation card, with Auto-rename on update, Dry run and Rename all files.](./img/run-automation.jpg)

| Setting                   | What it does                                                                                                                                      | Default |
| ------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------- | ------- |
| **Auto-rename on update** | Renames a video or image when its metadata changes in Cove. It can also move the file. See [Rename automatically](./how-to/rename-automatically). | Off     |

**Dry run** also uses the changes you have not saved. **Rename all files** asks you to confirm, then uses
your saved settings. It is unavailable while you have unsaved changes. See
[Rename messages](./troubleshooting#rename-messages).

## Token settings

![The Token settings card, showing the Date format option for $date.](./img/token-settings.jpg)

A card appears here only when your templates use its token.

### Performers and Tags

These cards shape `$performers` and `$tags`.

| Setting                         | What it does                                                                                      | Default                      | Valid values                                                             |
| ------------------------------- | ------------------------------------------------------------------------------------------------- | ---------------------------- | ------------------------------------------------------------------------ |
| **Separator**                   | The text between two names.                                                                       | A space                      | Any text                                                                 |
| **Max count**                   | The most names to use. Leave empty for no limit.                                                  | _No limit_                   | 1 or more                                                                |
| **On overflow**                 | What to do when there are more names than **Max count**. The first option leaves the token empty. | _Drop all when over the max_ | _Drop all when over the max_, _Keep the first N_                         |
| **Sort**                        | The order of the names.                                                                           | _Name (A→Z)_                 | _Name (A→Z)_, _Keep original order_, and for performers _By internal id_ |
| **Ignore genders** (performers) | Leaves out performers of these genders. A performer with no gender stays.                         | _(empty)_                    | The genders in the list                                                  |
| **Gender order** (performers)   | Puts these genders first, in this order. All others come last.                                    | _(empty)_                    | The genders in the list                                                  |
| **Only include**                | Uses only these performers or tags.                                                               | _(empty)_                    | Performers or tags in Cove                                               |
| **Never include**               | Leaves these performers or tags out.                                                              | _(empty)_                    | Performers or tags in Cove                                               |

**Max count** applies last. The other settings decide which names are left when it does.

### Date and duration format

| Setting             | What it does                                                                                                                                                                    | Default      |
| ------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------ |
| **Date format**     | How `$date` is written. Select one, or type your own with `yyyy`, `MM` and `dd`. `dd.MM.yyyy` gives `31.03.1999`. If the format is not valid, the name gets the default format. | `yyyy-MM-dd` |
| **Duration format** | How `$duration` is written. `hh\-mm\-ss` gives `02-16-00`. Put a `\` before each separator. If the format is not valid, the name gets the length in seconds.                    | `hh\-mm\-ss` |

## Destination routing

![The Destination routing card, with the unorganized, per-studio, per-tag and source-path sections and the sidecar options.](./img/routing.jpg)

A rule here replaces the destination in **Where files go**. The first kind of rule that matches an item
decides. [Which rule wins](./how-to/route-by-studio-or-tag#which-rule-wins) gives the order.

### When two rules of one kind match

- **Tag rules:** the first tag on the item that has a rule wins.
- **Studio rules:** the item's own studio wins, then the nearest parent.
- **Source-path rules:** an exact path wins over a regex, then the top rule wins.

### Unorganized destination

| Setting                                              | What it does                                                                                                                                         | Default |
| ---------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------- | ------- |
| **Route unorganized items to their own destination** | Sends items that are not marked **Organized** here, before any other routing rule. They are renamed even when **Only rename organized items** is on. | Off     |

When it is on, set **Under** and **Folder template** as in [Where files go](#where-files-go). If you
leave both as they are, unorganized items are renamed where they are.

### Per-studio and per-tag destinations

| Setting                     | What it does                                                                                                          | Default  |
| --------------------------- | --------------------------------------------------------------------------------------------------------------------- | -------- |
| **Per-studio destinations** | Sends one studio's items to their own destination. The rule also covers every sub-studio that has no rule of its own. | _(none)_ |
| **Per-tag destinations**    | Sends one tag's items to their own destination.                                                                       | _(none)_ |

Each of these cards, and **Source-path destinations**, has a switch in its header. When you turn it off,
the rules under it stop applying. Renamer keeps them, so you can turn them on again later.

### Source-path destinations

| Setting              | What it does                                                            | Default  |
| -------------------- | ----------------------------------------------------------------------- | -------- |
| **Source path**      | The folder that the file is in now.                                     | _(none)_ |
| **Match as a regex** | Reads **Source path** as a regular expression, which is case-sensitive. | Off      |

- `/data/incoming` covers the files directly in that folder.
- `^/data/incoming(/|$)` with **Match as a regex** covers that folder and everything below it.
- A rule with an empty **Source path** does nothing.
- When an item has several files, each file goes by its own folder.

Use `/` between folders on Windows too, such as `D:/incoming`.

A rule stops matching after it has moved a file. The next rename then moves that file to the default
destination. To keep the file there, add a second rule for the new folder with the same destination.

### Sidecar files and empty folders

A sidecar file is a second file with the same name as the video, such as a `.srt` subtitle.

| Setting                                                  | What it does                                                                                                                                             | Default   |
| -------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------- | --------- |
| **Also move sidecar files with these extensions**        | Moves and renames files that have the same name and one of these extensions, such as `srt`. A file that is already at the new name is never overwritten. | _(empty)_ |
| **Delete the source folder when a move leaves it empty** | Deletes a folder that a move left empty, but never a library path of Cove. Undo does not bring it back.                                                  | Off       |

A subtitle that Cove lists for a video always moves with it, such as `Beach.en.srt` with `Beach.mp4`. When
another video in the folder has a longer name that fits, the subtitle stays with that video: `Beach 2.srt`
belongs to `Beach 2.mp4`. When another subtitle already has the new name, the video and its subtitle both
get a number. Other files with the same name stay behind unless you add their extension. An
[undo](./how-to/undo) also moves the sidecar files back.

Cove can also list a subtitle as a text item. Renamer does not rename that item on its own. When the video
moves, the subtitle moves with it, and the text item keeps pointing at the file.

If you undo a rename after its source folder was deleted, the files stay in their new place. See
[Undo](./troubleshooting#undo).

## Advanced

![The Advanced card, with its five collapsed panels.](./img/advanced.jpg)

### Clean up the name

| Setting                            | What it does                                                                               | Default         | Valid values                      |
| ---------------------------------- | ------------------------------------------------------------------------------------------ | --------------- | --------------------------------- |
| **Illegal characters**             | What to do with characters that a filename cannot have.                                    | **Strip**       | **Strip**, **Replace with**       |
| **Space replacement**              | What to do with spaces, such as putting `.` or `_` in their place.                         | **Keep spaces** | **Keep spaces**, **Replace with** |
| **Remove characters**              | Deletes each of these characters from the name.                                            | `,#`            | Any characters                    |
| **Case**                           | Changes the whole name to one case.                                                        | _None_          | _None_, _lowercase_, _Title Case_ |
| **Convert accents to plain ASCII** | Writes `é` as `e`, for example.                                                            | Off             | On, off                           |
| **Normalize punctuation to ASCII** | Writes curly quotes as straight quotes, long dashes as `-`, and an ellipsis as three dots. | On              | On, off                           |

The text in **Replace with** cannot make a folder. Renamer leaves out a `/` or `\` in it. Use the folder
template to make folders.

### Length & collisions

| Setting                     | What it does                                                                                                                                                       | Default                                                                                                     |
| --------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ----------------------------------------------------------------------------------------------------------- |
| **Filename max length**     | The most characters in a filename.                                                                                                                                 | `255`                                                                                                       |
| **Full-path max length**    | The most characters in the full path. A file that goes to another drive needs a few more. If it does not fit, the dry run says **Too long to copy across drives**. | `259`                                                                                                       |
| **Drop order**              | The tokens to leave out when a name is too long, top first. If the name is still too long, Renamer cuts its end.                                                   | `videoCodec`, `audioCodec`, `frameRate`, `resolution`, `tags`, `studioCode`, `studio`, `performers`, `date` |
| **Duplicate suffix format** | What to add when another file has the new name. `{n}` is a number. The default gives `name (1).mp4`. A `/` or `\` in it is left out.                               | `" ({n})"`                                                                                                  |

### Cross-drive concurrency

| Setting                      | What it does                                                                                                                                        | Default | Valid values |
| ---------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- | ------- | ------------ |
| **Cross-volume concurrency** | How many files to copy between drives at once. Keep 1 unless both drives are SSDs, because a hard drive is slower with 2. For two SSDs, try 4 to 8. | `1`     | From 1 to 16 |
| **Same-volume concurrency**  | How many files to rename on one drive at once.                                                                                                      | `8`     | From 1 to 16 |

### Excludes

An excluded item or file is never renamed or moved, whatever other rules match it.

| Setting                    | What it does                                                                                                                                        | Default   |
| -------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- | --------- |
| **Exclude by tag**         | Skips items with any of these tags.                                                                                                                 | _(empty)_ |
| **Exclude by studio**      | Skips items of these studios and of their sub-studios.                                                                                              | _(empty)_ |
| **Exclude by source path** | Skips a file by the folder it is in. It works as in [Source-path destinations](#source-path-destinations): an exact path does not cover subfolders. | _(empty)_ |

[Choose which files get renamed](./how-to/choose-what-gets-renamed#skip-a-folder) has the steps.

### Field rewriting & name shaping

| Setting                                    | What it does                                                                                                                   | Default                       |
| ------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------ | ----------------------------- |
| **Per-token replacements**                 | Finds text in the value of one token and replaces it. The text is not a regex.                                                 | _(none)_                      |
| **Strip a leading article from the title** | Removes one article from the start of `$title`, so `The Matrix` gives `Matrix`. The articles are in the list below the switch. | Off, with `The`, `A` and `An` |
| **Remove spaces from studio names**        | Writes `Studio Ghibli` as `StudioGhibli`, in filenames and in folders.                                                         | Off                           |
| **Drop a performer already in the title**  | Leaves a performer out of `$performers` when `$title` has the full name.                                                       | Off                           |
| **Collapse repeated folder segments**      | Writes `/Foo/Foo/Bar` as `/Foo/Bar`. It does not change the filename.                                                          | On                            |

## Who can use Renamer

If you set up this Cove yourself, your account can do everything here. Any other account needs these
permissions:

| To do this                                            | The account needs                                               |
| ----------------------------------------------------- | --------------------------------------------------------------- |
| Open the Renamer page and change its settings.        | `extensions.configure` and `files.read`                         |
| Preview a kind, in a dry run or a confirmation.       | `files.read`, and the kind's read permission                    |
| Rename a kind.                                        | The kind's write permission                                     |
| Use **Rename selected**, which starts with a preview. | `files.read`, and the kind's read and write permissions         |
| Undo a rename.                                        | `files.read`, and both permissions for each kind in that rename |

Renamer needs `files.read` because it shows full paths. Cove hides paths from an account without that
permission.

| Kind           | Read permission | Write permission |
| -------------- | --------------- | ---------------- |
| Videos         | `videos.read`   | `videos.write`   |
| Images         | `images.read`   | `images.write`   |
| Audio          | `audios.read`   | `audios.write`   |
| Text documents | `texts.read`    | `texts.write`    |
