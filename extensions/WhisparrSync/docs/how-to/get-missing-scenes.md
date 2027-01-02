---
id: get-missing-scenes
title: Get the scenes you are missing
sidebar_position: 1
description: See which scenes of a studio or performer you do not have, and have Whisparr download them.
---

See which scenes of a studio or performer you do not have, and have Whisparr download the ones you
want. A scene in Whisparr is a video in Cove.

![The Missing tab listing a studio's scenes, each marked Unmonitored, with buttons to monitor it, search for it, choose a release, open it in Whisparr and exclude it.](../img/missing-scenes.jpg)

## Open the Missing tab

1. Open the studio's or performer's page in Cove.
2. Under the details, select **Missing**. It is the last tab in the row. In a narrow window, move the
   row to the left to reach it.
3. If the tab says that Whisparr does not have the studio or performer, select **Add to Whisparr…**,
   then **Add without monitoring**. This downloads nothing. The other choices in the menu start to
   [monitor](./monitor-studio-or-performer) it, which can download scenes.

   ![From the Studios page, a studio is opened. Its last tab, Missing, then Add to Whisparr and Add without monitoring fill the list.](../img/open-missing-tab.webp)

4. If the tab says that the list is incomplete, select **Add all scenes to Whisparr**. This downloads
   nothing either.
5. Wait while Whisparr adds the scenes. This can take several minutes, and the list updates by itself.

If no more scenes appear, see [The list is incomplete or stops
growing](../troubleshooting#the-list-is-incomplete-or-stops-growing).

Select a scene's picture or title to open it on StashDB in a new tab.

## Download one scene

The buttons are the icons at the bottom right of the card. Move the pointer over one to read its name.

1. Select the bookmark, **Monitor**. The badge at the left changes to a green **Monitored**. Whisparr
   now downloads the scene when an indexer, a site that it searches, has it.
2. To look for it now, select the magnifying glass, **Search**.
3. Wait. The badge shows how far the download is, and updates by itself.
4. When the download is finished, open the **Videos** page. The scene is there.

![On a card of the Missing tab, Monitor, then Search is selected. The badge shows the download, then the video is in Cove.](../img/download-demo.webp)

The picture is shortened. A real download can take minutes or hours.

To stop a download, select the **x** beside the badge. This deletes its files. See [Remove a
download](./control-scenes#remove-a-download).

A card can also say one of these:

| What a card can say                     | What to do                                                                                                                                                                                                                                                                                                   |
| --------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| _You may already have this scene._      | A video in your library has the same file fingerprint, but no ID. Select its title to open it, and compare. If it is the same scene, [add the ID](../troubleshooting#videos-with-no-id), and the scene leaves the list. If not, or if you want another copy, select **Monitor anyway** or **Search anyway**. |
| _Whisparr is searching for this scene._ | Only the search started. If nothing downloads, see [A search finds nothing](../troubleshooting#a-search-finds-nothing), or [choose a release yourself](./control-scenes#choose-a-release-yourself).                                                                                                          |
| **Review download**                     | The file is there and [waits for you](../troubleshooting#import-a-download-that-waits-for-you).                                                                                                                                                                                                              |
| Whisparr's own reason                   | The download failed, or Whisparr could not import it. See [what to do](../troubleshooting#the-whisparr-icon-the-whisparr-tab-and-library-cards). When the download has left Whisparr's queue, the reason is in Whisparr, under **Activity → History**.                                                       |
| _Not released yet_                      | The release date is in the future. You can monitor the scene now, and Whisparr downloads it when an indexer has it.                                                                                                                                                                                          |

## Download several scenes

1. Move the pointer over a card and select the checkbox in its top left corner. Do the same for the
   other cards. **Select shown** selects the whole page.
2. In the bar above the cards, select **Monitor**, then confirm.
3. To look for the scenes now, select **Search**, then confirm.

   ![The Missing tab with two cards selected, and the bar above the cards with Select shown, Monitor, Search and Exclude.](../img/missing-selected.jpg)

A selection covers one page of the list. The result is in **Settings → Operations → Jobs**.

**Monitor** and **Search** skip the scenes that you may already have, and a line above the cards says how
many. To see which video it is, select the same button on the card. If StashDB or ThePornDB does not send
the file fingerprints, Cove cannot check. It then goes on, and the line says how many scenes it did not check.

## Monitor the whole list

1. To list only the scenes you want, use the search box or **Filters**. For example, select **Year**,
   choose the year of release, then select **Apply**.
2. Above the cards, select **Monitor all listed**.
3. Read the confirmation. It says how many scenes it covers, on every page, and warns you if some can
   be scenes you already have.
4. Confirm.

**Monitor all listed** also skips the scenes that you may already have, when Cove can check them. It does not show when
Whisparr already monitors every scene in the list. **Unmonitor all listed** does the reverse and deletes nothing.

You can also filter by performer, tag and status, and on a performer's page by **Studio**. A scene with no release date
is in no year. **Status** shows only when the listed scenes have different states, or when the studio or performer has
excluded scenes.

### Get only one studio's scenes of a performer

1. On the performer's **Missing** tab, select **Filters → Studio**.
2. In **Search studios**, type a part of the studio's name. Choose the studio, then select **Apply**.
3. Select **Monitor all listed**, read the confirmation, then confirm.

**Studio** shows only when the list has scenes of more than one studio. A sub-studio is an entry of its own.

This monitors only the scenes that are listed now. If you monitor the performer, Whisparr gets the new scenes of every
studio. To get only some studios, do not monitor the performer, and do these steps again from time to time. You can also
[monitor the studio](./monitor-studio-or-performer) itself.

## Exclude a scene you do not want

An excluded scene leaves the list. Whisparr stops monitoring it and does not add it again. No file is
deleted.

1. On the card, select the crossed circle, **Exclude**. To exclude several scenes, select their checkboxes, then
   select **Exclude** in the bar above the cards.
2. Read the question, then confirm.

To bring a scene back:

1. Select **Filters → Status → Excluded**, then **Apply**. The list shows only the excluded scenes.
2. On the card, select the curved arrow, **Remove exclusion**. For several scenes, select their
   checkboxes, then select **Remove exclusion** in the bar.
3. Select **Clear all** beside the filter to see the missing scenes again.

The scene is in the list again, but this does not monitor it. If Whisparr still monitored it, Whisparr can download it,
and a message on the tab says so. A monitored studio or performer can also add the scene as monitored.

The filter shows only excluded scenes that Whisparr still has. To bring back another one, go to
**Settings → Import Lists → Import List Exclusions** in Whisparr and remove it there. Then open the
studio or performer in Whisparr and select **Refresh & Scan**. If Whisparr monitors that studio or
performer, it adds the scene again, monitored, and can download it.

## Good to know

- **A video with no ID can show as missing.** Cove warns you only for the buttons on the **Missing** tab,
  and only when StashDB or ThePornDB answers and knows the fingerprint of your file. If not, Whisparr can download a
  scene you already have. Add the ID first. See [Videos with no
  ID](../troubleshooting#videos-with-no-id).
- **The number on the tab does not update by itself.** Open the page again to update it.
- **A parent studio does not list the scenes of its sub-studios.** Open the page of the sub-studio.
  Cove's **Include sub-studio content** does not change this tab.
