---
id: control-scenes
title: Control one or more scenes
sidebar_position: 3
description: Add, monitor, search for or exclude scenes in Whisparr without leaving Cove.
---

Add, monitor, search for or exclude a scene in Whisparr without leaving Cove. A scene in Whisparr is a
video in Cove.

## Control one scene

1. Open the video in Cove.
2. In the column of icons at the left, select the puzzle piece, **Whisparr**. Move the pointer over an icon to
   read its name. In a narrow window, the tabs are in a row under the player.

   ![On the Videos page, a video is opened. Then the puzzle piece in the icon column at the left opens the Whisparr tab.](../img/open-whisparr-tab.webp)

3. If you see **Add to Whisparr**, Whisparr does not have the scene yet. Select it. **Monitor** and
   **Search** then appear.
4. Select a [button](#what-each-button-does). It acts at once, without a confirmation.

The badge at the top right of the tab shows the new state, such as **Monitored**.

If a box says **Whisparr does not have your file**, [link the file](./link-your-files#link-the-file-of-one-scene)
before you monitor or search. If the tab says that the video has no StashDB ID, [add the
ID](../troubleshooting#add-an-id).

When a download failed or its import is blocked, the tab shows Whisparr's own reason. See [what the
messages mean](../troubleshooting#the-whisparr-icon-the-whisparr-tab-and-library-cards).

## Change the quality profile of a scene

The **Whisparr** tab shows the quality profile of a scene that Whisparr has.

1. On the tab, select the name beside **Quality profile**.
2. Select another profile. It changes at once.

Whisparr uses it for the next release it finds, also to replace a file it has. It does not search now.
To look for a file at once, select **Search**.

## Control several scenes

1. Open the **Videos** page.
2. Move the pointer over a card and select the checkbox in its top left corner. Do the same for the
   other cards.
3. In the bar above the cards, select **Whisparr**, near the right end.
4. Select an action. If a confirmation opens, read it, then confirm.

   ![Two videos are selected on the Videos page. In the bar above them, Whisparr, then Monitor, turns their badges green, and a line gives the result.](../img/select-videos.webp)

The badges in the picture show only when you [turn them on](./show-status-on-cards).

A line above the cards gives the result when the job ends, such as _4 scenes monitored, 1 skipped (not
in Whisparr)._ After **Remove exclusion**, it also says how many of the scenes Whisparr still monitors and
can download. It stays until you select **Dismiss**, start another action or leave the page. The results
of earlier jobs are in **Settings → Operations → Jobs**. **Settings** is the gear icon at the top right
of Cove. See [what the figures mean](../settings#what-the-linking-figures-mean).

## What each button does

| Button                         | What it does                                                                                                                                                                                                                | Can download                        |
| ------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------- |
| **Add to Whisparr** or **Add** | Adds the scene, unmonitored, with the [Quality profile](../settings#quality-profile) from the settings.                                                                                                                     | No                                  |
| **Monitor**                    | Whisparr downloads the scene by itself when your indexers, the sites it searches, offer it. In a selection, only the scenes Whisparr has: **Add** the others first.                                                         | Yes, later                          |
| **Unmonitor**                  | Stops automatic downloads of the scene. Nothing is deleted.                                                                                                                                                                 | No                                  |
| **Search**                     | Whisparr looks for the scene now. For a selection, only the monitored scenes.                                                                                                                                               | Yes, at once                        |
| **Exclude**                    | Unmonitors the scene and puts it on Whisparr's exclusion list, so it is not added again. No file is deleted.                                                                                                                | No                                  |
| **Remove exclusion**           | Takes the scene off that list. Whisparr does not start to monitor it, but it can download a scene that it still monitors. If Whisparr does not have the scene, a monitored studio or performer can add it again, monitored. | Yes, later, if Whisparr monitors it |

## Good to know

- **Monitor and Search can download a scene you already have.** This happens when Whisparr does not have
  your file for it.
- **A selection has a limit.** Select 100 or fewer scenes for **Search**, and 1,000 or fewer for the
  other actions.
- **A search does not always find something.** _Whisparr is searching for this scene._ means only that
  the search started. See [A search finds nothing](../troubleshooting#a-search-finds-nothing).
- **Upgrades until** is the quality at which Whisparr stops replacing your file with a better one. If
  the line is not there, the quality profile does not allow upgrades.
- **You need permission to use Whisparr Sync.** See [who can use it](../settings#who-can-open-and-change-these-settings). Without it the buttons do not
  appear.
