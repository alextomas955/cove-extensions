---
id: missing
title: Browse what you do not own
sidebar_position: 4
---

Whisparr Sync adds a **Missing** tab to studio and performer pages in Cove. It lists the scenes your
Whisparr knows about for that entity and your library does not hold, tells you whether Whisparr is
monitoring each one, and lets you mark them wanted.

A tag page carries no Missing tab. A tag names no entity Whisparr holds a catalog under, so there
is nothing to list it against.

Connect an instance first. See the [Settings reference](./settings).

## Where the tab is

In the row of tabs on a studio or performer page, after Cove's own tabs. A number sits beside
the name. Cove asks for that number when the page loads, so it is there before you open the tab.

## Where the list comes from

**From your Whisparr.** The tab asks the connected instance which scenes it lists for that entity,
and takes out the ones your library already holds. Your metadata source is not asked for a scene
list at all.

Whisparr lists a studio's or a performer's own works. It holds those only for an entity it has been
told about, which the tab offers to do; see below.

Your Whisparr uses one metadata source, StashDB or ThePornDB, and the tab follows it. That source is
what says which scene in Whisparr is which video in your library, so Cove must also have it
configured under Settings → Data Sources & Data → Metadata Servers. If Cove names none, the tab
says so and names the setting to fill in.

## An entity Whisparr does not have yet

Whisparr lists scenes only for an entity it holds, so a studio or performer it has never been told
about has no list to compare against. The tab says so and offers **Add to Whisparr…**.

Select it and a panel opens with one row per way your Whisparr can take the entity. Nothing is sent
until you select a row, and leaving the panel sends nothing.

| Row                        | What Whisparr does with the entity                                          |
| -------------------------- | --------------------------------------------------------------------------- |
| **Add without monitoring** | Lists its scenes and wants none of them. Nothing is searched or downloaded. |
| **Monitor new releases**   | Monitors it, and excludes every scene released before now, for good.        |
| **Monitor all scenes**     | Monitors it, and adds and monitors older scenes as well as new ones.        |

Every row registers the entity on the Whisparr root folder for the library folder that holds most of
its files. An entity with no files goes to the first root folder Whisparr offers. If Cove has no
agreed Whisparr folder for that library folder, the panel says _Cove does not know this folder's
path in Whisparr. Enter it under "Folder paths in Whisparr" in Settings → Extensions → Whisparr
Sync._ and nothing is sent.

A row your Whisparr cannot carry out for this entity is left out of the panel. A studio gets all
three. A performer gets **Add without monitoring** and **Monitor all scenes**, because Whisparr Sync offers no
new-releases scope for a performer.

**Monitor all scenes asks you to confirm.** The confirmation says that Whisparr monitors every scene
it lists that you do not own and adds older scenes it has not excluded, which spends indexer traffic
and disk. It says that older scenes rarely appear in your indexers' RSS feeds, so they usually need
**Search all monitored**. For a studio it also says that narrowing the scope back later does not
undo it. Cancel and nothing is sent.

After **Add without monitoring** you monitor what you choose, one scene at a time or as a selection. The two
monitor rows do the same thing as the Whisparr button beside **Edit**; see
[Monitor a studio or a performer](./monitoring).

After **Add without monitoring**, that Whisparr button is named **Whisparr: Unmonitored**, because
Whisparr has the entity and wants none of its scenes. Monitoring the entity from the button makes
Whisparr want the scenes its catalog brings in from then on, and **Monitor all scenes** also
monitors the scenes it already lists. Without monitoring it, the button's menu still offers
[Link my files](./monitoring#link-my-files), to link the files you already own, and **Search all
monitored**, to search for the scenes you monitored.

If Cove has no ID for the entity from the metadata source your Whisparr uses, the tab says that
instead: Whisparr cannot be told which entity it is, so there is nothing to add.

## A studio or performer Whisparr added by itself

Whisparr adds a studio and its performers by itself when one of their scenes is added, for example
by **Sync library to Whisparr**. It does not read in the rest of their scenes. The line under the
bar then reads, for example, **Whisparr lists 2 of about 1,231, because it was never asked for the
rest.**

Select **List every scene** beside that line. Whisparr reads in the whole list, as it does after
**Add without monitoring**. Nothing is monitored or downloaded. Monitoring the studio or performer
from the Whisparr button reads in the list too.

## What the number means

**The number is how many scenes you are missing**: what Whisparr lists for the entity, minus what
your library already holds. A studio whose scenes you all own reads zero. There is no number when you
own every scene Whisparr lists but Whisparr was never asked for the whole list.

The range at the left of the bar above the grid, such as `41-80 of 205`, is your position in that
same set, so the cards on screen and the figure beside them always agree.

A page holds at most forty scenes.

## An entity you have just added or monitored

Whisparr reads a studio's or a performer's scenes in over the minutes after you add or monitor it,
so the list is short to begin with. While that runs, a line under the bar says how far it has got,
such as **Whisparr is still adding scenes: 340 of about 1,205 so far.** The second figure is your
metadata source's own count of the same catalog. When no scene is listed yet, the tab says the
same in place of the cards, such as _Whisparr is still adding the scenes StashDB lists for this
studio: 0 of about 1,205 so far. This list updates by itself._

The tab reads the list again every 15 seconds while it grows, so you do not need to select
**Refresh**. The line goes once Whisparr lists as many scenes as your source counts, and the tab is
then listing the whole catalog.

When the count has not changed for two minutes, the tab stops reading and the line changes. Select
**Refresh** to read the list again later. A count that stops short of your source's is explained in
[The Missing tab count stops short of the source's count](./troubleshooting#the-missing-tab-count-stops-short-of-the-sources-count).

A studio added with **Monitor new releases** never catches up, and shows no progress line. See
[Older scenes of a studio do not appear](./troubleshooting#older-scenes-of-a-studio-do-not-appear).

## What each card says

Each card carries the scene's cover, title, release date, studio, performers, description and its
tag count. A row the source gave no value for is left out rather than drawn empty. A
scene with no cover gets a placeholder tile carrying the title.

One pill on each card says what your Whisparr holds for that scene:

| Pill        | What it means                                      |
| ----------- | -------------------------------------------------- |
| Monitored   | Whisparr holds the scene and is monitoring it.     |
| Unmonitored | Whisparr holds the scene and is not monitoring it. |

Every scene on this tab is one Whisparr already has an entry for, since the list is Whisparr's own,
so each card reads **Monitored** or **Unmonitored**. A scene removed from Whisparr while the tab is
open reads **Not added** after a **Search**, until the tab reads the list again. See **Search**
under [What each card's two buttons do](#what-each-cards-two-buttons-do).

A scene you excluded in Whisparr is not on the list at all, so there is no pill for it.

A scene in your Whisparr's download queue also states where it is, beneath the buttons, in
Whisparr's own words:

| Line                           | What it means                                                              |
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

The line is read with the page. Press **Refresh** to read it again. Cove asks your Whisparr's queue
about the scenes on the page you are looking at and no others, in one request per page. When the
queue does not answer, the cards show no line.

## Open a scene at its source

The cover and the title are links. Follow either and the scene opens at your metadata source, in a
new tab. The checkbox and the two buttons act on the card where they are.

A card your Whisparr holds an entry for also carries a small link button before its two buttons.
Select it to open the scene's own page in Whisparr, in a new tab. Its name is _Open \<title\> in
Whisparr_. It uses the **Whisparr web address** from the [settings](./settings#connection).

This works on both sources. Each one shows its scenes only to a reader signed in to it, so follow a
link without an account there and you land on that site's sign-in page instead of the scene.

A card whose Whisparr entry carries no cover takes one from your metadata source. This works where
your Whisparr uses ThePornDB. Where it uses StashDB, the card keeps the placeholder tile. A
scene neither your Whisparr nor your metadata source holds a picture for keeps the placeholder too.

## What each card's two buttons do

Every control on this tab that changes Whisparr is unavailable until every
[setup check](./settings#setup-check) passes. It names the check that failed.

**Monitor** registers the scene in Whisparr and marks it wanted. It downloads nothing. Whisparr
acquires what it wants on its own schedule.

On a card that reads **Monitored**, the same button reads **Unmonitor**. It stops Whisparr wanting
that scene. It deletes nothing and leaves the scene in Whisparr.

**Search** asks Whisparr to look for that one scene and to download what it finds. It acts on that
scene alone and on nothing else the entity monitors. **This button and the selection bar's
Search are the only actions on the tab that download.**

A button whose request is still on its way is dimmed and says so. A press that did not take puts the
card back as it was and states the reason beneath the buttons.

A search Whisparr took is confirmed beneath the buttons: "Whisparr is searching for this scene. What
it downloads appears in Cove after the import." The line goes at your next press on that card.

Press **Search** on a scene Whisparr has no entry for and it says so rather than reporting a
failure. The card reads **Not added**, and the scene leaves the list once the tab has read Whisparr
again.

Both buttons need permission to configure extensions. Reading the tab needs Cove's **Videos** view
permission (`videos.read`). Nothing on this tab marks or unmarks a scene under a studio or performer
your Cove account cannot see.

## Act on several scenes at once

Tick the checkbox on a card to start a selection. A bar appears above the grid with the number
selected and three gestures:

| Gesture      | Keys  |
| ------------ | ----- |
| Select all   | `s a` |
| Invert       | `s i` |
| Deselect all | `s n` |

Those are Cove's own list gestures, so a key sequence you rebound elsewhere in Cove works here too.
The keys work without clicking in the grid first.

The bar carries **Monitor** and **Unmonitor**. **Monitor** marks every ticked scene wanted and
**Unmonitor** stops Whisparr wanting them, each in one background job. Nothing is downloaded. The
job's progress and its result appear in **Settings → Operations → Jobs**, under a name such as **[Whisparr Sync]
Monitor 3 scenes, Vixen**. It ends with how many it monitored, how many were already monitored and
how many Whisparr refused. A scene Whisparr already monitored counts as already monitored and is not
written again. **Unmonitor** reads the same way, with "unmonitored". While it runs, each ticked card
shows **Working** in place of its pill. When the job ends, the cards show what Whisparr now holds.

The bar also carries **Search**. It asks Whisparr to search every indexer for the ticked scenes and
to download what it finds. Cove asks you to confirm first, and the confirmation names how many
scenes you ticked. Whisparr gets one search for all of them, in one background job. The job ends
with how many scenes Whisparr is searching for. A ticked scene Whisparr has no entry for is not
searched, and the job says how many those were.

A started job clears the ticks. A press refused before the job started keeps them and says why in
red under the selection bar, so you can fix the cause and press again. When a job ends with scenes
Whisparr refused, the same place says how many, such as _2 of 12 scenes were not changed._

**A selection covers the page you are looking at and nothing more.** Changing page clears the ticks.
There is no select-everything-that-matches gesture. Use **Monitor all listed** or **Unmonitor all
listed** below for the whole list.

The scenes Cove already has are a separate list, and adding those to Whisparr lives on the
Whisparr button beside **Edit**. See
[Add my scenes](./monitoring#add-my-scenes).

## Mark the whole list at once

**Monitor all listed**, at the right of the toolbar, marks every scene the list currently shows as wanted.
It downloads nothing, the same way each card's **Monitor** downloads nothing.

Press it and Cove asks you to confirm first. The confirmation names how many scenes the run covers,
which is the number of scenes in the list. The scenes you already have and the ones you excluded in
Whisparr are not in it, and the search and filters in force narrow it. Cancel and nothing is sent.

**Monitor all listed** is unavailable while the list is empty: when a search or the filters match
nothing, or when the tab states a reason in place of the cards. Its name then gives the reason,
_This list has no scenes._ It is also unavailable while a job from this tab runs. See [When the tab shows a message](#when-the-tab-shows-a-message). Where the cards stay on
screen under a reason, **Monitor all listed** stays available.

The run works from the search and the facet values in force, not from the page you are on, so it
covers every page of the narrowed list. Your browser sends no list of scenes: Cove works out the same
set on the server that it drew for you.

It runs in the background, one job, named such as **[Whisparr Sync] Monitor every listed scene,
Vixen**. It reports the same three counts a selection's run reports. While it runs, every card on
screen shows **Working** in place of its pill. When the job ends, the cards
show what Whisparr now holds. It needs permission to configure extensions, as each card's own
**Monitor** does.

The run reads the list once, when it starts. If the list cannot be read, the run marks nothing. This
includes a list where Whisparr did not answer with its exclusion list, because that list would carry
the scenes you excluded. The job is recorded as failed and its result reads "Nothing was monitored,
because the list of missing scenes could not be read". Press **Monitor all listed** again once the
list reads.

**Unmonitor all listed**, beside it, undoes **Monitor all listed**. It stops Whisparr wanting every scene the list
currently shows. The scenes stay in Whisparr and nothing is deleted. It asks you to confirm the same
way, covers the same scenes, is unavailable at the same times, and reports the same counts with
"unmonitored".

## Narrow the list

One bar above the grid carries the tab's name, the range you are looking at and every control:

- **Search titles** narrows the whole catalog, not the page you are on. Typing settles before the
  list is re-read.
- The ordering control offers **Newest first**, **Oldest first** and **Title A-Z**. With none
  picked, **Newest first** is in force and the control names it. A scene with no release date
  sorts last under both date orderings.
- A **Statuses** dropdown with **Monitored** and **Unmonitored**, which narrows the list to the
  scenes Whisparr is monitoring or to the ones it is not.
- One dropdown each for **Performers** and **Tags**, listing every performer and tag the missing
  scenes carry. It reads what it covers while nothing is picked, such as **All tags**, and reads the
  value once you pick one. Choose the first entry again to clear it.
- A value in force the list does not carry stays in the dropdown, so you can always clear it.
- **Refresh** reads the page again. It also checks the setup and the Whisparr button again, so a
  warning left from while Whisparr was down clears once Whisparr is back.

Every one of these travels in the page address, so the link you copy shows the reader what you were
looking at. Changing any of them takes you back to the first page.

A page past the end of the list opens the last page instead. This happens when the last page's only
scene leaves the list, or a link names a page the list no longer has.

## When the tab shows a message

When the tab cannot list scenes, or a control you expected is absent, it says why.
[The Missing tab shows a message instead of scenes](./troubleshooting#the-missing-tab-shows-a-message-instead-of-scenes)
lists every message and what to do. A studio's tab that shows nothing is explained in
[A studio's Missing tab shows nothing](./troubleshooting#a-studios-missing-tab-shows-nothing).

## Hide a scene for good

Do it in Whisparr, on its own exclusion list. A scene on that list drops off this tab and stays off.
Whisparr Sync has no control that hides a scene, and nothing here writes to that list.
