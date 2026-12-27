---
id: scenes
title: Control one scene, or a selection of scenes
sidebar_position: 6
---

Whisparr Sync adds a **Whisparr** tab to each scene's page in Cove. The tab shows what Whisparr has
for the scene, with buttons to add, monitor, search for or exclude it. A Whisparr button in the videos
selection bar does the same for many scenes.

Connect Whisparr first. See the [Quick start](./quick-start).

## What the tab says

The scene's state is at the top right: **Monitored**, **Unmonitored**, **Not added**, **Excluded**,
**Unknown** or **No usable ID**. When Whisparr has the scene, the tab shows these facts:

| Fact                | What it is                                                                |
| ------------------- | ------------------------------------------------------------------------- |
| **File quality**    | The quality of the file Whisparr has.                                     |
| **Quality profile** | The Whisparr profile that decides which files it accepts.                 |
| **Upgrades until**  | The quality at which Whisparr stops replacing the file with a better one. |

Without **File quality**, Whisparr has no file for the scene. Without **Upgrades until**, the profile
does not allow upgrades.

While the scene is in Whisparr's download queue, the tab shows its progress, such as **Downloading**
and **45%**. The [Missing tab](./missing#what-each-card-says) lists what each word means.

**Open in Whisparr**, at the bottom, opens the scene's page in Whisparr in a new tab.

## When Whisparr does not have your file

When Cove has a file for the scene and Whisparr does not, a box says **Whisparr does not have your
file**. If the scene is monitored, Whisparr downloads it again when your indexers offer it. Link your
file to stop that.

1. In the box, select **Link my file**.
2. When the job ends, read its result at the bottom of the tab, for example _1 folder created, 1 file
   linked, 1 imported by Whisparr._
3. Wait for the box to go away. The tab checks for two minutes. If the box is still there after that,
   open the tab again later.

Linking downloads nothing. See [Link the files you already own](./linking) for how it works, and
[A job says some files were not linked](./troubleshooting#a-job-says-some-files-were-not-linked) when
the result says that the file was not linked.

To link new files by themselves, turn on
[Link new files after each Cove scan](./linking#link-new-files-after-each-cove-scan).

## The buttons

The tab shows only the buttons that apply to the scene's state. None asks for confirmation.

| State                                           | Button               | What it does                                                                                |
| ----------------------------------------------- | -------------------- | ------------------------------------------------------------------------------------------- |
| **Not added**                                   | **Add to Whisparr**  | Adds the scene, unmonitored. Downloads nothing.                                             |
| **Unmonitored**                                 | **Monitor**          | Tells Whisparr to want the scene. It downloads when your indexers offer it.                 |
| **Monitored**                                   | **Unmonitor**        | Tells Whisparr to stop wanting the scene. Files you already have stay.                      |
| **Unmonitored** or **Monitored**                | **Search**           | Asks Whisparr to look for the scene now and download what it finds.                         |
| **Not added**, **Unmonitored** or **Monitored** | **Exclude**          | Unmonitors the scene and puts it on Whisparr's exclusion list, so Whisparr does not add it. |
| **Excluded**                                    | **Remove exclusion** | Takes the scene off that list. Does not monitor it again.                                   |

- **Add to Whisparr** uses the [Quality profile](./settings#quality-profile) from the settings and the
  [Whisparr root folder that holds the file](./settings#which-root-folder-an-add-uses).
- **Search** is not shown while the scene is in the download queue, except after **Download failed**
  or **Import failed**.
- A line under the buttons says when they can download the scene again or get a better file. Whisparr
  gets a better file only when the scene's quality profile allows upgrades.
- After **Search**, _Whisparr is searching for this scene._ does not mean that it found one. When it
  does, the tab shows the download the next time you open it.
- If **Exclude** unmonitors the scene but cannot exclude it, the tab says why. Select **Exclude**
  again.

An amber box names a problem and how to fix it. While a [setup check](./settings#setup-check) fails,
the buttons are unavailable. [The scene tab shows a
message](./troubleshooting#the-scene-tab-shows-a-message) lists every message.

## Act on a selection of scenes

1. In Cove's videos list, select the scenes.
2. In the selection bar, select **Whisparr**.
3. Select a row.
4. If a confirmation opens, read it, then confirm.

| Row                  | What it does                                                                          | Asks first | Limit        |
| -------------------- | ------------------------------------------------------------------------------------- | ---------- | ------------ |
| **Add**              | Adds the scenes Whisparr does not have, unmonitored. Nothing is downloaded.           | No         | 1,000 scenes |
| **Monitor**          | Tells Whisparr to want the scenes it has. They can download.                          | Yes        | 1,000 scenes |
| **Unmonitor**        | Tells Whisparr to stop wanting them. Nothing is deleted.                              | No         | 1,000 scenes |
| **Search**           | Asks Whisparr to look for the scenes it is monitoring, and to download what it finds. | Yes        | 100 scenes   |
| **Exclude**          | Unmonitors the scenes and puts them on Whisparr's exclusion list. Deletes no file.    | Yes        | 1,000 scenes |
| **Remove exclusion** | Takes the scenes off that list. Does not monitor them again.                          | No         | 1,000 scenes |

**Monitor** and **Search** can download a scene again when Whisparr does not have your file for it.
See [When Whisparr does not have your file](#when-whisparr-does-not-have-your-file).

**Search** has a lower limit because Whisparr searches every indexer for each scene. See [A selection
is refused](./troubleshooting#a-selection-is-refused).

### What the job reports

Your choice runs as one job, such as **[Whisparr Sync] Search, 3 scenes**, in **Settings → Operations
→ Jobs**. While **Show Whisparr status** is on, each selected card says **Working** until the job
ends.

The result counts the scenes, such as _10 scenes added, 2 already in Whisparr, 1 refused by
Whisparr._ **Search** ends with, for example, _Whisparr is searching for 3 scenes._ If you are still
on the page, the panel opens again with the result after every **Search**, and when a scene failed or
was skipped.

| The result says           | What it means                                                                                                                           |
| ------------------------- | --------------------------------------------------------------------------------------------------------------------------------------- |
| already …                 | The scene was already in the state you asked for. Nothing was sent for it.                                                              |
| refused by Whisparr       | Whisparr did not accept the change. The reason is in Whisparr, under **System → Log Files**.                                            |
| not confirmed by Whisparr | Whisparr gave no clear answer. It can have made the change.                                                                             |
| skipped                   | Cove sent nothing for the scene. For example, it has no usable ID, Whisparr does not have it or does not monitor it, or it is excluded. |

A scene that Whisparr excluded by itself because of its release date becomes your own exclusion when
you select **Exclude**. **Add my scenes** and **Sync library to Whisparr** then leave it out.

## Permissions

- Reading the tab needs Cove's **Videos** view permission (`videos.read`).
- Every button that changes Whisparr needs permission to configure extensions
  (`extensions.configure`). Without it, the tab shows no buttons and the selection bar has no Whisparr
  button.
