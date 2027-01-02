# Renamer

Renamer is a Cove extension (`com.alextomas955.renamer`) that names your files from the metadata Cove
holds, and can sort them into folders.

![The Renamer settings page, with the filename template and a live preview of the new names.](https://raw.githubusercontent.com/alextomas955/cove-extensions/main/extensions/Renamer/docs/img/settings-overview.jpg)

- A dry run lists each old name, new name and destination before anything changes.
- Auto-rename renames a video or image when you save a change to it.
- The path in Cove is updated together with the file.
- Files can move to another drive. Renamer checks for free space first, and deletes the original only after it has
  compared the copy with it.
- You can undo a rename for 7 days, the most recent one first.
- It works on videos, images, audio and text documents.

## Requirements

- Cove 1.9.0 or later

## Install

1. In Cove, open **Settings → Extensions → Discover**. **Settings** is the gear icon at the top
   right of Cove.
2. Search for **Renamer**, then select **Install**.

To install a specific release, download its ZIP from
[Releases](https://github.com/alextomas955/cove-extensions/releases) and use **Install from ZIP...** in
the **⋯** menu on the same page.

## Documentation

The docs site has step-by-step guides with screenshots:

- [Quick start](https://alextomas955.github.io/cove-extensions/extensions/renamer/quick-start) - install, choose a naming pattern, preview and rename.
- [How-to guides](https://alextomas955.github.io/cove-extensions/extensions/renamer/how-to/sort-into-folders) - folders, automatic renames, undo, renaming a few items, per-studio routing.
- [Troubleshooting](https://alextomas955.github.io/cove-extensions/extensions/renamer/troubleshooting) - what each badge and message means.
- [Naming templates](https://alextomas955.github.io/cove-extensions/extensions/renamer/templates) and [Settings reference](https://alextomas955.github.io/cove-extensions/extensions/renamer/settings) - every token and setting.
- [Changelog](https://alextomas955.github.io/cove-extensions/extensions/renamer/changelog).

How it works inside: [Architecture](https://alextomas955.github.io/cove-extensions/extensions/renamer/architecture).

To work on the code, see [Contributing](https://alextomas955.github.io/cove-extensions/contributing). The
C# test project is `src/Renamer.Tests`, and the end-to-end suite is `--project=renamer`.
