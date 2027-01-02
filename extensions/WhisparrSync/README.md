# Whisparr Sync

Whisparr Sync is a Cove extension (`com.alextomas955.whisparrsync`) that lets you use Whisparr v5 from
inside Cove.

![The Missing tab of a studio, listing scenes Whisparr has and the library does not, each with its state and buttons to monitor, search for and exclude it.](https://raw.githubusercontent.com/alextomas955/cove-extensions/main/extensions/WhisparrSync/docs/img/missing-scenes.jpg)

- **See what you are missing.** A **Missing** tab on each studio and performer page lists the scenes that Whisparr
  has and you do not.
- **Control Whisparr from Cove.** Monitor or search for a scene, a studio, a performer or a selection, and exclude
  the scenes you do not want. You can also [choose a release yourself](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/control-scenes#choose-a-release-yourself),
  and pause all new downloads.
- **Downloads show up in Cove automatically.** When Whisparr imports a file, Cove adds the video with its details.
  [Feature movies](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/feature-movies) are added too.
- **Whisparr knows what you have.** It uses your own files where they are. It can then also delete a file, when
  it downloads a better one or when you delete the scene with its files there.
- **Whisparr knows what you deleted.** When you delete a video whose file Cove linked or imported from Whisparr, Cove
  unmonitors its scene, so Whisparr does not download it again.

## Requirements

- Cove 1.9.0 or later
- The latest version of Whisparr v5, and its API key. To download, Whisparr needs an indexer and a download client
- The folder where Whisparr keeps its files (its root folder) must be a Cove library path, or a folder inside one
- In Cove, a metadata server for the source Whisparr uses, StashDB or ThePornDB
- For an account other than the owner's, a role with [permission to use Whisparr Sync](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/settings#who-can-open-and-change-these-settings)

## Install

Not released yet, so **Discover** does not list it. After the release:

1. Select the gear icon at the top right of Cove, then **Extensions → Discover**.
2. Search for **Whisparr Sync**, then select **Install**.

## Documentation

- [Quick start](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/quick-start) - from install to a first download in Cove.
- [Get the scenes you are missing](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/get-missing-scenes), [monitor a studio or performer](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/monitor-studio-or-performer) and [control one or more scenes](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/control-scenes).
- [Link the files you have](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/link-your-files), [change, move or convert a linked file](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/change-a-linked-file), [use Whisparr Sync with Renamer](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/use-with-renamer) and [choose folders and file names](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/folders-and-names).
- [Show Whisparr status on cards](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/show-status-on-cards), and add the widget with Whisparr's queue to Cove's home page.
- [Troubleshooting](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/troubleshooting) - what to do when something does not work.
- [Settings reference](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/settings) - the setup check and every setting.
- [Changelog](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/changelog).

To work on the code, see [Contributing](https://alextomas955.github.io/cove-extensions/contributing). The
C# test project is `src/WhisparrSync.Tests`, and the end-to-end suite is `--project=whisparr-sync`.
