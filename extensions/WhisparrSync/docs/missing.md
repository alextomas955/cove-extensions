---
id: missing
title: Browse what you do not own
sidebar_position: 4
---

Whisparr Sync adds a **Missing** tab to studio and performer pages in Cove. It lists the scenes your
Whisparr knows about for that entity and your library does not hold, tells you whether Whisparr is
monitoring each one, and lets you mark them wanted.

A tag page carries no Missing tab. A tag names no entity Whisparr holds a catalogue under, so there
is nothing to list it against.

Connect an instance first. See the [Settings reference](./settings.md).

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
about has no list to compare against. The tab says so and offers **Add to Whisparr...**.

Select it and a panel opens with one row per way your Whisparr can take the entity. Nothing is sent
until you select a row, and leaving the panel sends nothing.

| Row                        | What Whisparr does with the entity                                          |
| -------------------------- | --------------------------------------------------------------------------- |
| **Add without monitoring** | Lists its scenes and wants none of them. Nothing is searched or downloaded. |
| **Monitor new releases**   | Monitors it, and excludes every scene released before now, for good.        |
| **Monitor all scenes**     | Monitors it, and adds and monitors older scenes as well as new ones.        |

Every row registers the entity on the Whisparr root folder for the library folder that holds most of
its files. An entity with no files goes to the first root folder Whisparr offers. If Cove has no
agreed Whisparr folder for that library folder, the panel says _Cove doesn't know where Whisparr
keeps this folder. Enter its path under "Where Whisparr holds your folders" in Settings → Extensions
→ Whisparr Sync._ and nothing is sent.

A row your Whisparr cannot carry out for this entity is left out of the panel. A studio gets all
three. A performer gets **Add without monitoring** and **Monitor all scenes**, because Whisparr Sync offers no
new-releases scope for a performer.

**Monitor all scenes asks you to confirm.** The confirmation says that Whisparr monitors every scene
it lists that you do not own and adds older scenes it has not excluded, which spends indexer traffic
and disk. It says that older scenes rarely appear in your indexers' RSS feeds, so they usually need
**Search all monitored**. For a studio it also says that narrowing the scope back later does not
undo it. Cancel and nothing is sent.

After **Add without monitoring** you monitor what you choose, one scene at a time or as a selection. The two
monitor rows do the same thing as the Whisparr button beside the entity's name; see
[Monitor a studio or a performer](./monitoring.md).

After **Add without monitoring**, that Whisparr button reads _in Whisparr, not monitored_, because
Whisparr has the entity and wants none of its scenes. Monitoring the entity from the button makes
Whisparr want the scenes its catalogue brings in from then on, and **Monitor all scenes** also
monitors the scenes it already lists. Without monitoring it, the button's menu still offers **Reflect owned**, to
link the files you already own, and **Search all monitored**, to search for the scenes you
monitored.

If Cove holds no id for the entity from the metadata source your Whisparr uses, the tab says that
instead: Whisparr cannot be told which entity it is, so there is nothing to add.

## What the number means

**The number is how many scenes you are missing**: what Whisparr lists for the entity, minus what
your library already holds. A studio whose scenes you all own reads zero.

The range at the left of the bar above the grid, such as `41-80 of 1,205`, is your position in that
same set, so the cards on screen and the figure beside them always agree.

A page holds at most forty scenes.

## An entity you have just added or monitored

Whisparr reads a studio's or a performer's scenes in over the minutes after you add or monitor it,
so the list is short to begin with. While that runs, a line under the bar says how far it has got,
such as **Whisparr has 340 of about 1,205 so far.** The second figure is your metadata source's own count
of the same catalogue.

The tab reads the list again every 15 seconds while it grows, so you do not need to select
**Refresh**. The line goes once Whisparr lists as many scenes as your source counts, and the tab is
then listing the whole catalogue.

Whisparr never adds a scene on its Import List Exclusions, so its count can stop short of your
source's. When the count has not changed for two minutes, the tab stops reading and the line
changes, such as **Whisparr lists 1,204 of about 1,205. Scenes on its Import List Exclusions are
not listed.** Select **Refresh** to read the list again later.

A studio added with **Monitor new releases** never catches up. As Whisparr reads the catalogue, it
excludes every scene the studio released before that date, so the tab lists only what came out
since, and shows no progress line. Choosing **Monitor new releases** for a studio Whisparr already lists
removes none of the scenes it holds. See [A studio](./monitoring.md#a-studio).

To get the older scenes of a studio at **Monitor new releases** that shows nothing:

1. Beside the studio's name, select the Whisparr button.
2. Select **Monitor all scenes**, then select **Monitor all scenes** in the confirmation.
3. In Whisparr, go to **Settings** → **Import Lists** → **Import List Exclusions** and remove the
   studio's scenes.
4. In Whisparr, open the studio and select **Refresh & Scan**. Whisparr then reads the studio's
   catalogue again and adds the older scenes. Without this step it adds them only at its next daily
   refresh.
5. Back on the tab, select **Refresh**.

## What each card says

Each card carries the scene's cover, title, release date, studio, performers, description and its
tag and performer counts. A row the source gave no value for is left out rather than drawn empty. A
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
Whisparr_. It uses the **Whisparr web address** from the [settings](./settings.md#connection).

This works on both sources. Each one shows its scenes only to a reader signed in to it, so follow a
link without an account there and you land on that site's sign-in page instead of the scene.

A card whose Whisparr entry carries no cover takes one from your metadata source. This works where
your Whisparr uses ThePornDB. Where it uses StashDB, the card keeps the placeholder tile. A
scene neither your Whisparr nor your metadata source holds a picture for keeps the placeholder too.

## What each card's two buttons do

Every control on this tab that changes Whisparr is unavailable until every
[setup check](./settings.md#setup-check) passes. It names the check that failed.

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
job's progress and its result appear in Cove's job area, under a name such as **[Whisparr Sync]
Monitor 3 scenes, Vixen**. It ends with how many it monitored, how many were already monitored and
how many Whisparr refused. A scene Whisparr already monitored counts as already monitored and is not
written again. **Unmonitor** reads the same way, with "unmonitored". While it runs, each ticked card
shows **Working** in place of its pill. When the job ends, the cards show what Whisparr now holds.

The bar also carries **Search**. It asks Whisparr to search every indexer for the ticked scenes and
to download what it finds. Cove asks you to confirm first, and the confirmation names how many
scenes you ticked. Whisparr gets one search for all of them, in one background job. The job ends
with how many scenes Whisparr is searching for. A ticked scene Whisparr has no entry for is not
searched, and the job says how many those were.

A started run clears the ticks. A run refused before it started keeps them and says why above the
grid, so you can fix the cause and press again.

**A selection covers the page you are looking at and nothing more.** Changing page clears the ticks.
There is no select-everything-that-matches gesture. Use **Monitor all** or **Unmonitor all** below
for the whole list.

The scenes Cove already holds are a separate list, and registering those in Whisparr lives on the
Whisparr button beside the entity's name. See
[Add all missing](./monitoring.md#add-all-missing).

## Mark the whole list at once

**Monitor all**, at the right of the toolbar, marks every scene the list currently shows as wanted.
It downloads nothing, the same way each card's **Monitor** downloads nothing.

Press it and Cove asks you to confirm first. The confirmation names how many scenes the run covers,
which is the number of scenes in the list. The scenes you already have and the ones you excluded in
Whisparr are not in it, and the search and filters in force narrow it. Cancel and nothing is sent.

**Monitor all** is unavailable while the list is empty: when a search or the filters match nothing,
or when the tab states a reason in place of the cards. See
[What the tab says when it cannot answer](#what-the-tab-says-when-it-cannot-answer). Where the cards
stay on screen under a reason, **Monitor all** stays available.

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
because the list of missing scenes could not be read". Press **Monitor all** again once the list
reads.

**Unmonitor all**, beside it, undoes **Monitor all**. It stops Whisparr wanting every scene the list
currently shows. The scenes stay in Whisparr and nothing is deleted. It asks you to confirm the same
way, covers the same scenes, is unavailable at the same times, and reports the same counts with
"unmonitored".

## Narrow the list

One bar above the grid carries the tab's name, the range you are looking at and every control:

- **Search titles** narrows the whole catalogue, not the page you are on. Typing settles before the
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

## Why a control you expected is not there

**The tab leaves out a dropdown it has no values for. It does not show one greyed out.** If no
missing scene names a performer, there is no **Performers** dropdown. If no missing scene carries
a tag, there is no **Tags** dropdown. If every missing scene is monitored, or none is, there is
no **Statuses** dropdown. The orderings are the same whichever metadata source your
Whisparr uses.

## When a studio page shows nothing

A studio's tab lists only the scenes Whisparr files under that studio. Whisparr files each scene
under the one studio its metadata names, so a parent studio does not get the scenes of its
sub-studios. Some metadata sources list all of a network's scenes under its sub-studios. The parent
studio's tab then has no scenes and says the source lists no scenes for it.

To see those scenes, open the sub-studio's page in Cove. Cove's **Include sub-studio content**
toggle does not change this tab.

The tab says the same when the studio's id in Cove names the wrong studio at the source. If the
studio is not a parent studio, check its id on its page in Cove and correct it. Then press
**Refresh**.

## What the tab says when it cannot answer

The tab always says which of these it is in. Only the first four clear on a **Refresh**; the rest
need something changed. The sentences below are as a studio page that uses StashDB shows them. The
tab names the source your Whisparr uses, and a performer page says "this performer".

| What you see                                                                                                     | What to do                                                                                                           |
| ---------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------- |
| Couldn't reach StashDB to check what's missing. Try again shortly.                                               | Press **Refresh**.                                                                                                   |
| Couldn't read what Whisparr lists for this studio. Try again shortly.                                            | Press **Refresh**.                                                                                                   |
| Couldn't read what you've excluded in Whisparr, so this list may include scenes you excluded. Try again shortly. | Press **Refresh**. The cards stay on screen.                                                                         |
| Cove couldn't check this just now. These are the last values it read.                                            | Press **Refresh**. The cards stay on screen.                                                                         |
| No Whisparr instance is connected. Connect one under Settings → Extensions → Whisparr Sync.                      | Connect one. See the [Settings reference](./settings.md).                                                            |
| Set up a StashDB source under Settings → Data Sources & Data → Metadata Servers.                                 | Add the source there.                                                                                                |
| No StashDB id for this studio. Identify it in Cove first.                                                        | Give the studio an id from the source your Whisparr uses, on its page in Cove. An exact name match is tried as well. |
| No titles match that search.                                                                                     | Clear the search.                                                                                                    |
| No scenes match these filters. Clear them to see the whole catalogue.                                            | Clear the filters.                                                                                                   |
| StashDB lists no scenes for this studio. The StashDB link on this studio may be wrong.                           | Open a sub-studio, or correct the id. See [When a studio page shows nothing](#when-a-studio-page-shows-nothing).     |
| You own every scene Whisparr lists for this studio.                                                              | Nothing. Whisparr lists fewer scenes than StashDB counts, and the line under the bar says why.                       |
| You own every scene StashDB lists for this studio.                                                               | Nothing.                                                                                                             |

## Hide a scene for good

Do it in Whisparr, on its own exclusion list. A scene on that list drops off this tab and stays off.
Whisparr Sync has no control that hides a scene, and nothing here writes to that list.
