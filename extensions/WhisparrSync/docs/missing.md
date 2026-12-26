---
id: missing
title: Browse what you do not own
sidebar_position: 4
---

Whisparr Sync adds a **Missing** tab to studio and performer pages in Cove. It lists the scenes
Whisparr has for that entity and your library does not, tells you whether Whisparr is monitoring
each one, and lets you mark them wanted.

A tag page carries no Missing tab. Whisparr keeps no catalog for a tag, so there is nothing to
compare it against.

Connect an instance first. See the [Settings reference](./settings).

## Where the tab is

In the row of tabs on a studio or performer page, after Cove's own tabs. The number beside the name
is how many scenes you are missing. See [What the number means](#what-the-number-means).

## Where the list comes from

**From Whisparr.** The tab asks Whisparr which scenes it has for that entity, and takes out the
ones your library already has. The metadata source is not asked for a scene list at all.

Whisparr has a studio's or a performer's scenes only after the entity is added to it, which the tab
offers to do; see below.

Whisparr uses one metadata source, StashDB or ThePornDB, and the tab follows it. That source is
what says which scene in Whisparr is which video in your library, so Cove must also have it
configured under Settings → Data Sources & Data → Metadata Servers. If Cove names none, the tab
says so and names the setting to fill in. The name is a link only when your Cove account can open
Cove's settings. Otherwise, ask an administrator to add the metadata server.

## An entity Whisparr does not have yet

Whisparr has scenes only for an entity it has, so a studio or performer that is not in Whisparr has
no list to compare against. The tab says, for example, _Whisparr does not have this studio. Add it to
see which of its scenes you do not have._ and offers **Add to Whisparr…**.

Select it and a panel opens under the button, with one row per way Whisparr can add the entity.
Each row states what it does. Nothing is sent until you select a row. Press Escape or Tab, or select
outside the panel, to close it without sending anything.

| Row                        | What Whisparr does with the entity                                                                             |
| -------------------------- | -------------------------------------------------------------------------------------------------------------- |
| **Add without monitoring** | Adds the entity and its scenes, and Cove links the files you already have. Nothing is monitored or downloaded. |
| **Monitor new releases**   | Monitors it. New scenes can download. Older scenes go on Whisparr's exclusion list.                            |
| **Monitor all scenes**     | Monitors it. New and older scenes can download.                                                                |

Every row also starts a [Link my files](./linking) job for the entity, so Whisparr shows the scenes
you already have as on disk rather than missing.

Every row adds the entity with the [Quality profile](./settings#quality-profile) from the settings,
in the Whisparr root folder that holds most of its files. If Cove cannot use that profile or finds
no root folder, nothing is sent and the tab says why. See [Which root folder an add
uses](./settings#which-root-folder-an-add-uses).

A row Whisparr cannot carry out for this entity is left out of the panel. A studio gets all
three. A performer gets **Add without monitoring** and **Monitor all scenes**, because Whisparr Sync offers no
new-releases scope for a performer.

**Monitor all scenes asks you to confirm.** The confirmation says that new and older scenes that you do
not have download when your indexers offer them, and that scenes on Whisparr's exclusion list stay
excluded. For a studio it also says that **Monitor new releases** does not stop the older ones. Select
**Cancel** and nothing is sent. To get older scenes now, select **Search all monitored** in the
[Whisparr button's menu](./monitoring#search-all-monitored) after the add.

**Monitor new releases asks you to confirm too.** Whisparr adds every older scene to its exclusion
list, and selecting **Monitor all scenes** later does not remove them.

After **Add without monitoring** you monitor what you choose, one scene at a time or as a selection. The two
monitor rows do the same thing as the Whisparr button beside **Edit**; see
[Monitor a studio or a performer](./monitoring).

After **Add without monitoring**, that Whisparr button is named **Whisparr: Unmonitored**, because
Whisparr has the entity and monitors none of its scenes. Monitoring the entity from the button makes
Whisparr want the scenes its catalog brings in from then on, and **Monitor all scenes** also
monitors the scenes it already has. Without monitoring it, the button's menu still offers
[Link my files](./monitoring#link-my-files), to link files you added since, and **Search all
monitored**, to search for the scenes you monitored.

If Cove has no ID for the entity from the metadata source Whisparr uses, the tab says that instead:
Whisparr cannot be told which entity it is, so there is nothing to add. Add the ID under **Remote
IDs** in the entity's **Edit** dialog.

## When the list is incomplete

Whisparr adds a studio and its performers by itself when one of their scenes is added, for example
by **Sync library to Whisparr**. It does not add the rest of their scenes. A box at the top of the
tab then says, for example, _This list is incomplete. Whisparr has 2 of about 1,231 scenes for this
studio._ The second figure is the metadata source's own count.

Select **Add all scenes to Whisparr** in that box. Whisparr adds every scene it can, and Cove links
the files you already have. Nothing is monitored or downloaded. **Monitor all scenes** under the
Whisparr button adds the scenes too. **Monitor new releases** does not. It excludes the older scenes.

The box has no button when your Cove account cannot change Whisparr. When the metadata source gives
no count, the box says _This list can be incomplete_ instead.

## While Whisparr adds scenes

Whisparr adds a studio's or a performer's scenes over the minutes after you ask for them. The box at
the top of the tab says how far it has got, such as _Whisparr has 340 of about 1,205 scenes for this
studio so far._ The tab reads the list again every 15 seconds, so you do not need to select
**Refresh**.

When you open the tab later and Whisparr still has fewer scenes than the source, a line above the
cards says so instead, and the tab reads the list again in the same way.

The box or the line goes once Whisparr has as many scenes as the source. When the count has not
changed for two minutes, the tab stops reading. Select **Refresh** to read the list again later. A
count that stops short of the source's is explained in
[The Missing tab count stops short of the source's count](./troubleshooting#the-missing-tab-count-stops-short-of-the-sources-count).

A studio added with **Monitor new releases** never has the older scenes. See
[Older scenes of a studio do not appear](./troubleshooting#older-scenes-of-a-studio-do-not-appear).

## What the number means

**The number is how many scenes you are missing**: what Whisparr has for the entity, minus what
your library already has. A studio whose scenes you all own reads zero. There is no number while the
tab says that the list is incomplete. Cove reads the number when the page loads. Reload the page to
update it.

The range at the left of the toolbar, such as `41-80 of 205`, is your position in the list below it.
While the box at the top of the tab is there, the range counts only the scenes Whisparr has so far.

A page holds 40 scenes until you choose another size in the toolbar. The largest page is 100 scenes.

## Videos with no ID from the source

Cove finds the scenes you own by the ID each video carries from the metadata source. It cannot match
a video with no ID, so a scene you own can be on this list. When the studio or performer has such
videos, a line above the cards counts them, such as _40 of your 153 videos have no StashDB ID._

1. Select **Show these videos**. The **Videos** tab opens with only those videos.
2. Add the ID under **Remote IDs** on a video's **Edit** tab. To match many videos, use the
   **Tagger** view of the Videos page.
3. Back on the **Missing** tab, select **Refresh**.

## What each card says

Each card carries the scene's cover, title, release date, studio, performers and description. A row the source gave no value for is left out rather
than drawn empty. A scene with no cover gets a placeholder tile carrying the title.

The pill at the bottom left of each card says what Whisparr has for that scene:

| Pill        | What it means                                    |
| ----------- | ------------------------------------------------ |
| Monitored   | Whisparr has the scene and is monitoring it.     |
| Unmonitored | Whisparr has the scene and is not monitoring it. |

Every scene on this tab is one Whisparr already has, since the list is Whisparr's own,
so each card reads **Monitored** or **Unmonitored**. A scene removed from Whisparr while the tab is
open reads **Not added** after a **Search**, until the tab reads the list again. See **Search**
under [What each card's buttons do](#what-each-cards-buttons-do).

A scene you excluded in Whisparr is not on the list at all, so there is no pill for it.

For a scene in Whisparr's download queue, the pill says where the download is instead, in Whisparr's
own words:

| Pill                           | What it means                                                              |
| ------------------------------ | -------------------------------------------------------------------------- |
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

This pill is read with the page. Select **Refresh** to read it again. Cove asks Whisparr's queue
about the scenes on the page you are looking at and no others, in one request per page. When the
queue does not answer, each card shows **Monitored** or **Unmonitored**.

## Open a scene at its source

The cover and the title are links. Select either and the scene opens at the metadata source, in a
new tab. The checkbox and the buttons act on the card where they are.

A card for a scene Whisparr has also carries a link icon, the last one at the bottom right. Select it
to open the scene's own page in Whisparr, in a new tab. Its name is _Open \<title\> in Whisparr_. It uses the **Whisparr web address** from the [settings](./settings#connection).

This works on both sources. Each one shows its scenes only to a reader signed in to it, so if you
open a link without an account there, you land on that site's sign-in page instead of the scene.

Where Whisparr uses ThePornDB, a scene with no cover in Whisparr takes one from ThePornDB. One page
takes at most 40 covers this way. Every other scene with no cover keeps the placeholder tile, and so
does each one where Whisparr uses StashDB.

## What each card's buttons do

The buttons are icons at the bottom right of the card. Hover over one to read its name.

Every control on this tab that changes Whisparr is unavailable until every
[setup check](./settings#setup-check) passes. It names the check that failed.

**Monitor** marks the scene wanted in Whisparr. It starts no search. Whisparr downloads the scene
when your indexers offer it.

On a card for a scene Whisparr monitors, the same button is **Unmonitor**. It stops Whisparr wanting
that scene. It deletes nothing and leaves the scene in Whisparr.

**Search** asks Whisparr to look for that one scene and to download what it finds. It acts on that
scene alone and on nothing else the entity monitors. **This button and the selection bar's
Search are the only actions on the tab that download.**

A button whose request is still on its way shows a spinner and is unavailable. A request that failed
puts the card back as it was and states the reason at the bottom of the card.

A search Whisparr took is confirmed beneath the buttons: _Whisparr is searching for this scene._ The
line goes the next time you select a button on that card. If the card says _Whisparr accepted the
search, but Cove could not confirm it._, look in Whisparr before you search again. See [Whisparr
accepted a search that Cove could not
confirm](./troubleshooting#whisparr-accepted-a-search-that-cove-could-not-confirm).

If you select **Search** on a scene Whisparr does not have, the card says _Monitor this scene first._
rather than reporting a failure. The card reads **Not added**, and the scene leaves the list once the tab has read Whisparr
again.

**Monitor** and **Search** send nothing for a scene you excluded in Whisparr. The card says _This
scene is excluded in Whisparr. Remove its exclusion there first._ An excluded scene can be
on this tab when you excluded it after the tab read the list, or when the tab says Cove could not
read Whisparr's exclusion list.

Both buttons need permission to configure extensions. Without it, every button on the tab is
unavailable and the tab says _Your Cove account cannot change Whisparr. It needs permission to
configure extensions._ Reading the tab needs Cove's **Videos** view permission (`videos.read`).
Without it the tab says only _Your Cove account cannot read this list. It needs the Videos view
permission._ It shows no search, filters or buttons, because **Refresh** needs the same permission.
Nothing on this tab marks or unmarks a scene under a studio or performer your Cove account cannot
see.

## Act on several scenes at once

Tick the checkbox on a card to start a selection. The selection bar appears under the toolbar with
the number selected. On a wide window the toolbar and the bar stay in view while you scroll. On a
narrow window the bar is at the bottom of the screen, where the **X** clears the selection. These
change the selection:

| Result                               | Button           | Keys  |
| ------------------------------------ | ---------------- | ----- |
| Every scene on the page is ticked    | **Select shown** | `s a` |
| Ticked and unticked scenes swap over | **Invert**       | `s i` |
| No scene is ticked                   | **Deselect all** | `s n` |

The keys are Cove's own list keys, so a key sequence you rebound elsewhere in Cove works here too.
They work before you tick a card.

The bar carries **Monitor** and **Unmonitor**. **Monitor** marks every ticked scene wanted and
**Unmonitor** stops Whisparr wanting them, each in one background job. **Monitor** asks you to
confirm first, because Whisparr downloads each scene when your indexers offer it. The job's progress
and its result appear in **Settings → Operations → Jobs**, under a name such as **[Whisparr Sync]
Monitor 3 scenes, Vixen**. It ends with a count such as _10 scenes monitored, 1 already monitored, 1
refused by Whisparr._ A scene Whisparr already monitored counts as already monitored and is not
written again. A scene you excluded in Whisparr is left out and counted as "excluded in Whisparr". A
scene for which Whisparr gave no answer counts as "not confirmed by Whisparr". **Unmonitor** reads
the same way, with "unmonitored". While it runs, each ticked card shows **Working** in place of its
pill. When the job ends, the cards show what Whisparr now has.

The bar also carries **Search**. It asks Whisparr to search every indexer for the ticked scenes and
to download what it finds. Cove asks you to confirm first, and the confirmation names how many
scenes you ticked. Whisparr gets one search for all of them, in one background job. The job ends
with how many scenes Whisparr is searching for, such as _Whisparr is searching for 3 scenes._ A
ticked scene Whisparr does not have is not searched, and neither is one you excluded in Whisparr.
The job says how many of each were skipped.

The answer to a button stands in the selection bar. With nothing selected, it stands above the
cards.

- When **Monitor** or **Unmonitor** has changed every ticked scene, the ticks go.
- When the job left a scene unchanged, the ticks stay and the bar shows the job's result. Fix the
  cause, then select the button again.
- When Cove could not start the job, the ticks stay and the bar says why in red.
- After **Search**, the ticks stay.

**A selection covers the page you are looking at and nothing more.** Changing page clears the ticks.
Nothing selects every page at once. Use **Monitor all listed** or **Unmonitor all
listed** below for the whole list.

The scenes Cove already has are a separate list, and adding those to Whisparr lives on the
Whisparr button beside **Edit**. See
[Add my scenes](./monitoring#add-my-scenes).

## Mark the whole list at once

**Monitor all listed**, in the toolbar, marks every scene the list currently shows as wanted. It
starts no search. Whisparr downloads each scene when your indexers offer it.

Select it and Cove asks you to confirm first. The confirmation names how many scenes the run covers,
which is the number of scenes in the list. The scenes you already have and the ones you excluded in
Whisparr are not in it, and the search and filters in force narrow it. Select **Cancel** and
nothing is sent.

The confirmation also warns you when some of your videos have no ID from the metadata source.
Whisparr can then download scenes you already have. See
[Videos with no ID from the source](#videos-with-no-id-from-the-source).

**Monitor all listed** stays visible and is unavailable at these times. Hover over it, or move the
keyboard focus to it, for the reason.

- The list is empty, for example when a search or the filters match nothing: _This list has no
  scenes._
- Cove could not read the list: _Cove could not read this list._ See
  [When the tab shows a message](#when-the-tab-shows-a-message).
- The list is still loading, for example after you change the search or a filter: _Cove is reading
  the list._
- A job from this tab is running: _Cove is waiting for Whisparr._

Where the cards stay on screen under a reason, **Monitor all listed** stays available.

The run works from the search and the filters in force, not from the page you are on, so it
covers every page of the narrowed list. Your browser sends no list of scenes: Cove works out the same
set on the server that it drew for you.

It runs in the background, one job, named such as **[Whisparr Sync] Monitor every listed scene,
Vixen**. It reports the same counts a selection's run reports. While it runs, every card in that
list shows **Working** in place of its pill. If you clear the search or a filter, the cards show
their pills again, although the job still runs. When the job ends, the cards show what Whisparr now
has. It needs permission to configure extensions, as each card's own **Monitor** does.

Cove checks the setup again when the job starts. If a check fails, nothing is changed and the result
says which one.

The run reads the list once, when it starts. If the list cannot be read, the run marks nothing. This
includes a list where Whisparr did not answer with its exclusion list, because that list would carry
the scenes you excluded. The job is recorded as failed and its result reads _Nothing was monitored.
Cove could not read the list of scenes. Try again._ Select **Monitor all listed** again once the
list reads.

**Unmonitor all listed**, beside it, undoes **Monitor all listed**. It stops Whisparr wanting every scene the list
currently shows. The scenes stay in Whisparr and nothing is deleted. It asks you to confirm the same
way, covers the same scenes, is unavailable at the same times, and reports the same counts with
"unmonitored".

## Narrow the list

The toolbar above the cards, headed **Missing**, is the one Cove's own lists have. The tab leaves it
out while Whisparr does not have the entity, and while an incomplete list has no scene to show.

- The search box narrows the whole list by title, not only the page you are on.
- The sort list offers **Release date** and **Title**. The arrow beside it changes the direction. The
  newest scene is first until you change it. A scene with no release date is last in both directions.
- **Filters** opens Cove's filter dialog, with **Performer**, **Tag** and **Status**. Select one, pick
  a value, then select **Apply**. Each takes one value. **Status** narrows the list to the scenes
  Whisparr monitors or to the ones it does not.
- Each filter in force is shown under the toolbar. Select its **X** to remove it, or **Clear all** to
  remove all of them.
- The page size list offers 20, 40, 60 and **Custom…**. Under **Custom…** you can enter any number
  up to 100.
- **Go to…**, beside the page numbers, opens the page you enter.
- The slider sets the card size. The Videos lists in Cove use the same size.

The search, the sort, the filters, the page and the page size are part of the page address, so the
link you copy shows the reader what you were looking at. A change to any of them except the page takes
you back to the first page.

**Refresh**, in the toolbar, reads the page again. It also checks the setup and the Whisparr button
again, so a warning left from while Whisparr was down clears once Whisparr is back.

When Cove could not read the list, the reason stands above the toolbar and the count reads
**Unavailable**. The search and the filters stay. Select **Refresh**, or **Try again** in the panel
below.

A page past the end of the list opens the last page instead. This happens when the last page's only
scene leaves the list, or a link names a page the list no longer has.

## When the tab shows a message

When the tab cannot list scenes, or a control you expected is absent, it says why. When a new read
cannot help, for example because the studio has no ID from the metadata source, the tab has no
search, filters or page size. It shows only the reason and **Refresh**. [The Missing tab shows a
message instead of scenes](./troubleshooting#the-missing-tab-shows-a-message-instead-of-scenes)
lists every message and what to do. A studio's tab that shows nothing is explained in [A studio's
Missing tab shows nothing](./troubleshooting#a-studios-missing-tab-shows-nothing).

## Hide a scene for good

Do it in Whisparr, on its own exclusion list. A scene on that list drops off this tab and stays off.
Whisparr Sync has no control that hides a scene, and nothing here writes to that list.
