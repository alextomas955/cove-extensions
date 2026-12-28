---
id: get-missing-scenes
title: Get the scenes you are missing
sidebar_position: 1
description: See which scenes of a studio or performer you do not have, and have Whisparr download them.
---

See which scenes of a studio or performer you do not have, and have Whisparr download the ones you
want. A scene in Whisparr is a video in Cove.

![The Missing tab listing a studio's scenes, each marked Unmonitored, with buttons to monitor it, search for it and open it in Whisparr.](../img/missing-scenes.jpg)

## Open the Missing tab

1. Open the studio's or performer's page in Cove.
2. Under the details, select **Missing**. It is the last tab in the row. In a narrow window, move the
   row to the left to reach it.
3. If the tab says that Whisparr does not have the studio or performer, select **Add to Whisparr…**,
   then **Add without monitoring**. This downloads nothing. The other choices in the menu start to
   [monitor](./monitor-studio-or-performer) it, which can download scenes. For a performer, **Monitor
   new releases** is a job, and the tab says if it could not finish.

   ![From the Studios page, a studio is opened. Its last tab, Missing, then Add to Whisparr and Add without monitoring fill the list.](../img/open-missing-tab.webp)

4. If the tab says that the list is incomplete, select **Add all scenes to Whisparr**. This downloads
   nothing either.
5. Wait while Whisparr adds the scenes. This can take several minutes. The list updates by itself.

If no more scenes appear, see [The list is incomplete or stops
growing](../troubleshooting#the-list-is-incomplete-or-stops-growing). If the studio is set to **Monitor new
releases**, [older scenes can be missing from the
list](../troubleshooting#older-scenes-of-a-studio-do-not-appear).

## Download one scene

The buttons are three icons at the bottom right of the card. Move the pointer over one to
read its name.

1. Select the bookmark, **Monitor**. The badge at the left changes to a green **Monitored**. Whisparr
   now downloads the scene by itself when one of your indexers, the sites it searches, offers it.
2. To look for it now, select the magnifying glass, **Search**.
3. Select **Refresh** above the cards to see how far the download is.
   When a download failed or Whisparr could not import it, the card shows Whisparr's own reason. See
   [what to do](../troubleshooting#the-whisparr-icon-the-whisparr-tab-and-library-cards).
4. When the download is finished, open the **Videos** page. The scene is there.

![On a card of the Missing tab, Monitor, then Search is selected. The badge shows the download, then the video is in Cove.](../img/download-demo.webp)

The picture is shortened. A real download can take minutes or hours.

_Whisparr is searching for this scene._ means only that the search started. If nothing downloads, see [A
search finds nothing](../troubleshooting#a-search-finds-nothing).

## Download several scenes

1. Move the pointer over a card and select the checkbox in its top left corner. Do the same for the
   other cards. **Select shown** selects the whole page.
2. In the bar above the cards, select **Monitor**, then confirm.
3. To look for the scenes now, select **Search**, then confirm.

   ![The Missing tab with two cards selected, and the bar above the cards with Select shown, Monitor and Search.](../img/missing-selected.jpg)

A selection covers one page of the list. To see the result, go to **Settings → Operations → Jobs**.
**Settings** is the gear icon at the top right of Cove.

## Monitor the whole list

1. To list only the scenes you want, use the search box or **Filters**. On a studio's page you can
   filter by performer: select **Performer**, choose one, then select **Apply**.
2. Above the cards, select **Monitor all listed**.
3. Read the confirmation. It says how many scenes it covers, on every page, and warns you if some can
   be scenes you already have.
4. Confirm.

**Unmonitor all listed** does the reverse and deletes nothing.

## Good to know

- **A video with no ID can show as missing.** If you monitor it, Whisparr can download a scene you
  already have. Add the ID first. See [Videos with no ID](../troubleshooting#videos-with-no-id).
- **A parent studio does not list the scenes of its sub-studios.** Open the page of the sub-studio.
- **You can hide a missing scene for good.** On its card, select the third icon, **Open in Whisparr**.
  In Whisparr, select **Delete**. Turn on **Add List Exclusion**, leave **Delete Movie Folder** off,
  then select **Delete**.
- **You need permission to configure extensions, `extensions.configure`.** Without it you can read the
  list, but the buttons are unavailable.
