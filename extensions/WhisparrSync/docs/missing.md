---
id: missing
title: Browse what you do not own
sidebar_position: 4
---

The **Missing** tab on a studio or performer page lists the scenes Whisparr has for it and your
library does not. From there you can monitor scenes and search for them.

The tab is after Cove's own tabs. Connect Whisparr first, and add a metadata server to Cove for the
source Whisparr uses, StashDB or ThePornDB. See the [Quick start](./quick-start).

## An entity Whisparr does not have yet

Whisparr lists scenes only for a studio or performer it has. For any other, the tab says, for example,
_Whisparr does not have this studio. Add it to see which of its scenes you do not have._

1. Select **Add to Whisparr…**.
2. Select a row:

   | Row                        | What Whisparr does                                                                  |
   | -------------------------- | ----------------------------------------------------------------------------------- |
   | **Add without monitoring** | Adds the studio or performer and its scenes. Nothing is monitored or downloaded.    |
   | **Monitor new releases**   | Monitors it. New scenes can download. Older scenes go on Whisparr's exclusion list. |
   | **Monitor all scenes**     | Monitors it. New and older scenes can download.                                     |

3. The two monitor rows ask you to confirm. Read the confirmation, then confirm.

Every row also [links the files you already have](./linking), so Whisparr does not show them as
missing. A performer has no **Monitor new releases** row.

The two monitor rows do the same as the Whisparr button beside **Edit**. [Monitor a studio or a
performer](./monitoring) says what each one means for older scenes. After **Add without monitoring**,
you monitor what you choose on this tab.

Cove adds with the [Quality profile](./settings#quality-profile) from the settings, in the
[Whisparr root folder that holds most of the files](./settings#which-root-folder-an-add-uses).

## While Whisparr adds scenes

Whisparr adds the scenes over some minutes. A box at the top of the tab says how far it has got, such
as _Whisparr has 340 of about 1,205 scenes for this studio so far._ The second figure is the metadata
source's own count. The tab updates by itself every 15 seconds.

When the count has not changed for two minutes, the tab stops updating. Select **Refresh** to read the
list again later. Whisparr's count can stay below the source's. See [The Missing tab count stops short
of the source's count](./troubleshooting#the-missing-tab-count-stops-short-of-the-sources-count).

## When the list is incomplete

Whisparr also adds a studio or performer by itself when one of its scenes is added, for example by
**Sync library to Whisparr**. It does not add the other scenes. The box then says, for example, _This
list is incomplete. Whisparr has 2 of about 1,231 scenes for this studio._

Select **Add all scenes to Whisparr** in the box. Nothing is monitored or downloaded, and Cove links
the files you already have.

A studio at **Monitor new releases** has no older scenes. See [Older scenes of a studio do not
appear](./troubleshooting#older-scenes-of-a-studio-do-not-appear).

## What the number means

The number beside **Missing** is how many scenes you do not have. Reload the page to update it. There
is no number while the list is incomplete.

The range at the left of the toolbar, such as `41-80 of 205`, is your place in the list.

## Videos with no ID from the source

Cove finds the scenes you own by the ID each video has from the metadata source. A video with no such
ID can show here as missing. A line above the cards counts these videos, such as _40 of your 153
videos have no StashDB ID._

1. Select **Show these videos**. The **Videos** tab opens with only those videos.
2. Add the ID under **Remote IDs** on a video's **Edit** tab. To match many videos, use the
   **Tagger** view of the Videos page.
3. Back on the **Missing** tab, select **Refresh**.

## What each card says

The pill at the bottom left says what Whisparr does with the scene:

| Pill                           | What it means                                                              |
| ------------------------------ | -------------------------------------------------------------------------- |
| Monitored                      | Whisparr wants the scene.                                                  |
| Unmonitored                    | Whisparr has the scene and does not want it.                               |
| Queued                         | The download client has the release and has not started it.                |
| Downloading 45%                | The download client is fetching it. The number is how much has arrived.    |
| Paused 45%                     | The download client has paused it.                                         |
| Pending                        | Whisparr is holding the release back, by a delay or for a download client. |
| Waiting to import              | The download finished and Whisparr has not imported it yet.                |
| Importing                      | Whisparr is importing it.                                                  |
| Unable to import automatically | The download finished and Whisparr needs you to import it by hand.         |
| Downloaded                     | The download finished.                                                     |
| Download failed                | The download client or Whisparr reported a failure.                        |
| Import failed                  | The download finished and its import failed.                               |
| Download warning               | The download client reported a problem. Whisparr's queue says what.        |
| Working                        | A job you started on this tab is still working on the scene.               |

Select **Refresh** to read the pills again.

The cover and the title open the scene at the metadata source in a new tab. The source shows it only
when you are signed in there.

## What each card's buttons do

The buttons are icons at the bottom right of the card. Hover over one to read its name.

| Button                         | What it does                                                                             |
| ------------------------------ | ---------------------------------------------------------------------------------------- |
| **Monitor**                    | Tells Whisparr to want the scene. It starts no search, but the scene can download later. |
| **Unmonitor**                  | Shown on a monitored scene. Whisparr stops wanting the scene. Nothing is deleted.        |
| **Search**                     | Whisparr looks for this one scene now and downloads what it finds.                       |
| **Open \<title\> in Whisparr** | Opens the scene's page in Whisparr in a new tab.                                         |

- After **Search**, the card says _Whisparr is searching for this scene._ If it says that Cove could
  not confirm the search, see [Whisparr accepted a search that Cove could not
  confirm](./troubleshooting#whisparr-accepted-a-search-that-cove-could-not-confirm).
- A request that fails gives its reason at the bottom of the card.
- _Monitor this scene first._ means that Whisparr no longer has the scene.
- _This scene is excluded in Whisparr. Remove its exclusion there first._ means that you excluded it
  after the tab read the list.
- While a [setup check](./settings#setup-check) fails, the buttons are unavailable and name the check.

## Act on several scenes at once

1. Tick the checkbox on each card. The selection bar appears.
2. Select **Monitor**, **Unmonitor** or **Search**.
3. **Monitor** and **Search** ask you to confirm. Read the confirmation, then confirm.

These buttons in the bar change the selection. The keys work before you tick a card too:

| Button           | Result                               | Keys  |
| ---------------- | ------------------------------------ | ----- |
| **Select shown** | Every scene on the page is ticked    | `s a` |
| **Invert**       | Ticked and unticked scenes swap over | `s i` |
| **Deselect all** | No scene is ticked                   | `s n` |

A selection covers one page. Changing the page clears it. For the whole list, use [Monitor all
listed](#mark-the-whole-list-at-once).

The action runs as one job, such as **[Whisparr Sync] Monitor 12 scenes, Northwind Films**, in
**Settings → Operations → Jobs**. Its result counts the scenes, such as _10 scenes monitored, 1
already monitored, 1 refused by Whisparr._ A search ends with, for example, _Whisparr is searching for
3 scenes._ [What the job reports](./scenes#what-the-job-reports) explains the figures.

- When every ticked scene was changed, the ticks go. Otherwise they stay, and the bar shows the
  result.
- When the bar says _Cove could not confirm that the job started. Check Settings → Operations →
  Jobs._, look there before you select the button again. The job can be running.

## Mark the whole list at once

**Monitor all listed**, in the toolbar, monitors every scene in the list, on every page. The search
and the filters narrow it. It starts no search, but each scene can download when your indexers offer
it. **Unmonitor all listed** does the reverse. It deletes nothing.

1. Optional: [narrow the list](#narrow-the-list).
2. Select **Monitor all listed** or **Unmonitor all listed**.
3. Read the confirmation, which says how many scenes the job covers, then confirm. Before **Monitor
   all listed**, it also warns you when some of your [videos have no
   ID](#videos-with-no-id-from-the-source), because Whisparr can then download scenes you already have.

The job reports the same figures as a selection's job. If it says _Nothing was monitored. Cove could
not read the list of scenes. Try again._, select the button again when the tab shows the list.

A button that is unavailable gives its reason when you hover over it:

- _This list has no scenes._
- _Cove could not read this list._ See [When the tab shows a message](#when-the-tab-shows-a-message).
- _Cove is reading the list._
- _Cove is waiting for Whisparr._ A job from this tab is running.

## Narrow the list

- The search box searches the titles of the whole list.
- The sort list offers **Release date** and **Title**. The arrow beside it changes the direction.
- **Filters** offers **Performer**, **Status** and **Tag**. Select one, choose a value, then select
  **Apply**. Each takes one value.
- To remove a filter, select its **X** under the toolbar. **Clear all** removes all of them.
- A page holds 40 scenes. The page size list goes up to 100, under **Custom…**.

The page address holds the search, the sort, the filters and the page, so you can copy a link to what
you see.

**Refresh** reads the list, the setup and the Whisparr button again.

## When the tab shows a message

When the tab cannot list scenes, it says why. [The Missing tab shows a message instead of
scenes](./troubleshooting#the-missing-tab-shows-a-message-instead-of-scenes) lists every message and
what to do.

## Hide a scene for good

Exclude the scene in Whisparr. A scene on Whisparr's exclusion list is not on this tab.

## Permissions

- Reading the tab needs Cove's **Videos** view permission (`videos.read`).
- Every button that changes Whisparr needs permission to configure extensions
  (`extensions.configure`). Without it, the buttons are unavailable.
