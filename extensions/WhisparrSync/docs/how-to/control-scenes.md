---
id: control-scenes
title: Control one or more scenes
sidebar_position: 3
description: Add, monitor, search for or exclude scenes in Whisparr without leaving Cove.
---

Add, monitor, search for or exclude a scene in Whisparr without leaving Cove. Use the **Whisparr** tab
on a video's page, or the selection bar for many videos.

## Control one scene

1. Open the video in Cove and select its **Whisparr** tab.

   ![The Whisparr tab of a scene: its state at the top right, the quality profile, and the buttons.](../img/scene-tab.jpg)

2. Select a button. The tab shows only the buttons that apply to the scene, and none asks you to
   confirm.

**Upgrades until** is the quality at which Whisparr stops replacing the file with a better one. Without
that line, the quality profile does not allow upgrades. Without **File quality**, Whisparr has no file
for the scene.

If a box says **Whisparr does not have your file**, [link the file](./link-your-files#link-the-file-of-one-scene)
before you monitor or search.

## Control several scenes

1. On the **Videos** page, select the videos.
2. In the selection bar, select **Whisparr**.
3. Select an action.
4. If a confirmation opens, read it, then confirm.

Follow the job under **Settings → Operations → Jobs**. Its result counts the scenes, and [these
figures](../settings#what-the-linking-figures-mean) say what was refused or skipped.

## What each button does

| Button                         | What it does                                                                                                 | Can download |
| ------------------------------ | ------------------------------------------------------------------------------------------------------------ | ------------ |
| **Add to Whisparr** or **Add** | Adds the scene, unmonitored, with the [Quality profile](../settings#quality-profile) from the settings.      | No           |
| **Monitor**                    | Whisparr downloads the scene when your indexers offer it.                                                    | Yes, later   |
| **Unmonitor**                  | Stops automatic downloads of the scene. Nothing is deleted.                                                  | No           |
| **Search**                     | Whisparr looks for the scene now. For a selection, only the monitored scenes.                                | Yes, at once |
| **Exclude**                    | Unmonitors the scene and puts it on Whisparr's exclusion list, so it is not added again. No file is deleted. | No           |
| **Remove exclusion**           | Takes the scene off that list. It does not monitor the scene again.                                          | No           |

## Good to know

- **Monitor and Search can download a scene you already have.** This happens when Whisparr does not have
  your file for it.
- **A selection has a limit.** Select 100 or fewer scenes for **Search**, and 1,000 or fewer for the
  other actions.
- **A search does not always find something.** _Whisparr is searching for this scene._ means only that
  the search started. Open the tab again later to see the download.
- **You need permission to configure extensions, `extensions.configure`.** Without it the buttons do not
  appear.
