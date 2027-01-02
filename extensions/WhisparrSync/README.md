# Whisparr Sync

Whisparr Sync is a Cove extension (`com.alextomas955.whisparrsync`) that connects Cove to
Whisparr v5, so that you can use Whisparr from inside Cove. Monitor studios, performers and scenes, find
the scenes you are missing, and get the downloads added to your library.

![The Missing tab of a studio, listing scenes Whisparr has and the library does not, each with its state and buttons to monitor, search for and exclude it.](https://raw.githubusercontent.com/alextomas955/cove-extensions/main/extensions/WhisparrSync/docs/img/missing-scenes.jpg)

- **You control Whisparr from Cove.** Monitor a studio, a performer, one scene or a selection. Before you monitor
  all scenes, Cove says how many there are. If releases use another studio name, tell Whisparr to search with it.
  You can [choose a release yourself](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/control-scenes#choose-a-release-yourself), also one that Whisparr refused.
  You can pause all new downloads, and resume them later. You can also remove a download that you do not want, and
  have Whisparr search for better files of the scenes you select.
- **You see what you are missing.** A **Missing** tab on each studio and performer page lists the scenes
  Whisparr has and you do not. You can filter it, for example to one studio's scenes of a performer.
- **Downloads arrive by themselves.** When Whisparr imports a file, Cove adds it to your library with its details.
  Cove also marks it as organized, if your Cove has that option for researched videos and you turned it on.
  When a file fits another scene better, Whisparr Sync takes you to Cove's list of these videos.
  When Whisparr finishes a download but does not import it, you compare it with its scene in Cove, and import or reject it there.
- **Feature movies arrive too.** Each movie that Whisparr imports becomes one video, and its **Whisparr** tab shows its
  status. Whisparr goes on using the file when you rename it, and when you move it but keep the name of its folder.
  Add, monitor and search for movies in Whisparr itself.
- **Whisparr knows what you have.** Whisparr uses your own files where they are. Cove does not move, copy or rename
  them. A library sync shows how many scenes are done and about how long is left. Whisparr can then also delete
  a file: when it downloads a better one, or when you delete the scene with its files there.
- **Whisparr knows what you deleted.** When you delete a video whose file Cove linked or imported from
  Whisparr, Cove unmonitors its scene there, so Whisparr does not download it again. You can also exclude it, or leave it monitored.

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

- [Quick start](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/quick-start) - from install to a first download that arrives in Cove.
- [Get the scenes you are missing](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/get-missing-scenes), [monitor a studio or performer](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/monitor-studio-or-performer) and [control one or more scenes](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/control-scenes).
- [Link the files you have](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/link-your-files), [use Whisparr Sync with Renamer](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/use-with-renamer) and [choose folders and file names](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/folders-and-names).
- [Show Whisparr status on cards](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/how-to/show-status-on-cards), and add the widget with Whisparr's queue to Cove's home page.
- [Troubleshooting](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/troubleshooting) - what to do when something does not work.
- [Settings reference](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/settings) - the setup check and every setting.
- [Changelog](https://alextomas955.github.io/cove-extensions/extensions/whisparr-sync/changelog).

To work on the code, see [Contributing](https://alextomas955.github.io/cove-extensions/contributing). The
C# test project is `src/WhisparrSync.Tests`, and the end-to-end suite is `--project=whisparr-sync`.
