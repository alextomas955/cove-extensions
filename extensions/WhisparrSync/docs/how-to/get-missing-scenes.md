---
id: get-missing-scenes
title: Get the scenes you are missing
sidebar_position: 1
description: See which scenes of a studio or performer you do not have, and have Whisparr download them.
---

See which scenes of a studio or performer you do not have, and have Whisparr download the ones you
want. A scene in Whisparr is a video in Cove.

![The Missing tab listing a studio's scenes, each marked Unmonitored, with buttons to monitor it, search for it, choose a release, exclude it and open it in Whisparr.](../img/missing-scenes.jpg)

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
5. Wait while Whisparr adds the scenes. This can take several minutes. The list updates by itself.

If no more scenes appear, see [The list is incomplete or stops
growing](../troubleshooting#the-list-is-incomplete-or-stops-growing).

To read more about a scene, select its picture or its title. The scene opens at StashDB, in a new tab.
The small icon after the title marks this.

## Download one scene

The buttons are the icons at the bottom right of the card. Move the pointer over one to read its name.

1. Select the bookmark, **Monitor**. The badge at the left changes to a green **Monitored**. Whisparr
   now downloads the scene by itself when one of your indexers, the sites it searches, offers it.
2. To look for it now, select the magnifying glass, **Search**.
3. Wait. The badge shows how far the download is, and updates by itself.
   When a download failed or Whisparr could not import it, the card shows Whisparr's own reason while
   the download is in Whisparr's queue. To see the reason after that, open **Activity → History** in
   Whisparr. See [what to do](../troubleshooting#the-whisparr-icon-the-whisparr-tab-and-library-cards).
   To stop the download, select the **x** beside the badge. See [Remove a
   download](./control-scenes#remove-a-download).
   If the card shows **Review download**, the file is there and [waits for
   you](../troubleshooting#import-a-download-that-waits-for-you).
4. When the download is finished, open the **Videos** page. The scene is there.

![On a card of the Missing tab, Monitor, then Search is selected. The badge shows the download, then the video is in Cove.](../img/download-demo.webp)

The picture is shortened. A real download can take minutes or hours.

_Whisparr is searching for this scene._ means only that the search started. If nothing downloads, see [A
search finds nothing](../troubleshooting#a-search-finds-nothing).

If Whisparr finds nothing that it accepts, select the list icon, **Choose a release**. It shows what your indexers
offer and why Whisparr refused it. See [Choose a release
yourself](./control-scenes#choose-a-release-yourself).

_Not released yet_ on a card means that the release date is in the future. You can monitor the scene
now. Whisparr then downloads it when one of your indexers offers it.

_You may already have this scene._ on a card means that a video in your library has the same file
fingerprint as the scene, but no ID. Cove did not ask Whisparr for the scene yet.

1. Select **Open the video** and compare it with the scene.
2. If it is the same scene, [add the ID](../troubleshooting#videos-with-no-id) to the video. The scene
   then leaves the list.
3. If it is not, or you want another copy, select **Monitor anyway** or **Search anyway**.

## Download several scenes

1. Move the pointer over a card and select the checkbox in its top left corner. Do the same for the
   other cards. **Select shown** selects the whole page.
2. In the bar above the cards, select **Monitor**, then confirm.
3. To look for the scenes now, select **Search**, then confirm.

   ![The Missing tab with two cards selected, and the bar above the cards with Select shown, Monitor, Search and Exclude.](../img/missing-selected.jpg)

**Monitor** and **Search** skip the scenes that you may already have, and a line above the cards says how
many. To see which video it is, select the same button on the card. If StashDB or ThePornDB does not send
the file fingerprints, Cove cannot check. It then goes on, and the line says how many scenes it did not check.

A selection covers one page of the list. To see the result, go to **Settings → Operations → Jobs**.
**Settings** is the gear icon at the top right of Cove.

## Monitor the whole list

1. To list only the scenes you want, use the search box or **Filters**. For example, select **Year**,
   choose the year of release, then select **Apply**. You can also filter by performer, tag and status.
   A scene with no release date is in no year. **Status** shows only when the listed scenes have different
   states, or when the studio or performer has excluded scenes. On a performer's page you can filter by
   **Studio** too. See [Get only one studio's scenes of a performer](#get-only-one-studios-scenes-of-a-performer).
2. Above the cards, select **Monitor all listed**.
3. Read the confirmation. It says how many scenes it covers, on every page, and warns you if some can
   be scenes you already have.
4. Confirm.

**Monitor all listed** also skips the scenes that you may already have, when Cove can check them.

**Monitor all listed** does not show when Whisparr already monitors every scene in the list.
**Unmonitor all listed** does the reverse and deletes nothing.

### Get only one studio's scenes of a performer

1. On the performer's **Missing** tab, select **Filters → Studio**.
2. In **Search studios**, type a part of the studio's name. Choose the studio, then select **Apply**.
3. Select **Monitor all listed**, read the confirmation, then confirm.

**Studio** shows only when the listed scenes are not all from the same studio. A sub-studio is a studio of
its own in the list. Studios with the same name are one entry, which lists the scenes of all of them. A
scene whose studio has no ID at StashDB or ThePornDB is in no studio.

The filter does not change what Whisparr adds later. A performer that you monitor gets the new scenes of
every studio. To get only some studios, add the performer without monitoring, and do these steps again from
time to time. You can also [monitor the studio](./monitor-studio-or-performer) itself.

## Exclude a scene you do not want

An excluded scene leaves the list. Whisparr stops monitoring it and does not add it again. No file is
deleted.

1. On the card, select the crossed circle, **Exclude**. It acts at once.
2. To exclude several scenes, select their checkboxes. In the bar above the cards, select **Exclude**,
   then confirm.

To bring a scene back:

1. Select **Filters → Status → Excluded**, then **Apply**. The list shows only the excluded scenes.
2. On the card, select the curved arrow, **Remove exclusion**. For several scenes, select their
   checkboxes, then select **Remove exclusion** in the bar.
3. Select **Clear all** beside the filter to see the missing scenes again. The scene is in the list. It is
   not monitored, unless it was still monitored in Whisparr. Whisparr can then download it, and a
   message on the tab says so.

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
- **You need permission to use Whisparr Sync.** See [who can use it](../settings#who-can-open-and-change-these-settings). Without it you can read the
  list, but the buttons are unavailable.
