---
id: get-missing-scenes
title: Get the scenes you are missing
sidebar_position: 1
description: See which scenes of a studio or performer you do not have, and have Whisparr download them.
---

See which scenes of a studio or performer you do not have, and have Whisparr download the ones you
want. The **Missing** tab on the studio's or performer's page lists them.

![The Missing tab listing a studio's scenes, each marked Unmonitored, with buttons to monitor it, search for it and open it in Whisparr.](../img/missing-scenes.jpg)

## Open the Missing tab

1. Open the studio's or performer's page in Cove and select **Missing**.
2. If the tab says that Whisparr does not have the studio or performer, select **Add to Whisparr…**,
   then **Add without monitoring**. The other rows also start
   [monitoring](./monitor-studio-or-performer).
3. If the tab says that the list is incomplete, select **Add all scenes to Whisparr**.
4. Wait while Whisparr adds the scenes. This can take several minutes. The list updates by itself.

If no more scenes appear, see [The list is incomplete or stops
growing](../troubleshooting#the-list-is-incomplete-or-stops-growing). If the studio is set to **Monitor new
releases**, [older scenes can be missing from the
list](../troubleshooting#older-scenes-of-a-studio-do-not-appear).

## Download one scene

The buttons are icons at the bottom right of the card. Hover over one to read its name.

1. Select the bookmark icon, **Monitor**. The scene can now download when your indexers offer it.
2. To look for it now, select the magnifying glass, **Search**.
3. Select **Refresh** to see how far the download is.

![A scene on the Missing tab is monitored and downloads, then appears in Cove's Videos list.](../img/download-demo.webp)

When Whisparr has imported the file, the scene is in your Cove library.

## Download several scenes

1. Tick the checkbox on each card. The selection bar appears. **Select shown** ticks the whole page.
2. Select **Monitor**, then confirm.
3. To look for the scenes now, select **Search**, then confirm.

A selection covers one page of the list. Follow the job under **Settings → Operations → Jobs**.

## Monitor the whole list

1. Use the search box and **Filters** to narrow the list to the scenes you want.
2. In the toolbar, select **Monitor all listed**.
3. Read the confirmation. It says how many scenes it covers, on every page, and warns you if some can
   be scenes you already have.
4. Confirm.

This starts no search, but each scene can download when your indexers offer it. **Unmonitor all
listed** does the reverse and deletes nothing.

## Good to know

- **A video with no ID can show as missing.** If you monitor it, Whisparr can download a scene you
  already have. Add the ID first. See [Videos with no ID](../troubleshooting#videos-with-no-id).
- **A parent studio does not list the scenes of its sub-studios.** Open the page of the sub-studio.
- **Adding a studio or performer also [links your files](./link-your-files).** Whisparr then knows which
  of its scenes you have.
- **You can hide a scene for good.** Open the scene in Whisparr and select **Delete**. Turn on **Add List
  Exclusion**, leave **Delete Movie Folder** off, then select **Delete**.
- **You need permission to configure extensions, `extensions.configure`.** Without it you can read the
  list, but the buttons are unavailable.
