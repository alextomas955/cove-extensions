---
id: monitoring
title: Monitor a studio or a performer
sidebar_position: 2
---

Whisparr Sync puts one Whisparr button on a studio page and a performer page in Cove. From it you
ask the Whisparr instance you connected to start monitoring that studio or performer, to stop, and
to change how much of its catalogue the monitor covers.

Connect an instance first. See the [Settings reference](./settings.md).

## Where the button is

In the row of buttons beside the entity's name, at the left of the row, before Cove's own controls.

The button carries Whisparr's own mark instead of a word, in full colour.

The button reads the state from Whisparr each time you open the page. While that read is on its way
the button is an empty outline and cannot be pressed. Once Whisparr answers:

- **Not monitored:** a plain border and the mark.
- **Monitored:** an accent-coloured border, a faint accent tint behind the mark, and a tick in the
  bottom corner.

When Whisparr answers the read with a reason instead of a state, the button names the status as
unknown rather than as not monitored.

A studio or performer added with **Add without monitoring** on the Missing tab looks not monitored,
because Whisparr wants none of its scenes. Its name says _in Whisparr, not monitored_, so you can
tell that the add took. Its menu offers to monitor it, **Add all missing**, **Reflect owned** and
**Search all monitored**. It does not offer **Unmonitor**.

The button has no visible label, so its accessible name is the only name it has. That name says
whether Whisparr has the entity and whether it monitors it. It also carries the reason when the
button cannot be pressed. Hover the button to read the same text.

## Turn monitoring on

Click the button to open its menu. Arrow keys move between items and Escape closes it.

Turning monitoring on for an entity your Whisparr already holds asks Whisparr to read its catalogue
straight away, as adding one does.

### A studio

The menu offers Whisparr's own two scopes. Each row is named for what it does to you rather than for
the setting it carries.

| Row                      | Whisparr's scope | What the request carries                    |
| ------------------------ | ---------------- | ------------------------------------------- |
| **Monitor new releases** | Future Scenes    | A date gate set to the moment you press it. |
| **Monitor all scenes**   | All Scenes       | No date gate.                               |

**Monitor new releases excludes the back catalogue for good.** Whisparr adds an exclusion for every
scene released before the date gate instead of adding the scene, and switching to all scenes later
does not remove those exclusions. The row says so under its name.

Whisparr's own two names are what the **Default monitor scope** setting is spelled with.

**Future Scenes is the default.** It is what a request naming no scope is treated as. The menu marks
no row until Whisparr monitors the studio.

On a studio your Whisparr already holds, the row you choose sets its scope before monitoring is
turned on. A date gate the studio already has is kept when you choose **Monitor new releases**.

Each row draws a glyph and its own name and nothing else. Three things to know before you press one:

- **All Scenes monitors the back catalogue.** When Whisparr next reads the studio it adds older
  scenes it has not excluded, and with its **Monitor New Items** setting on it monitors each one. On
  a studio Whisparr already lists scenes for, Cove also monitors every listed scene you do not own,
  after linking the files you do own. A monitored scene downloads when your indexers offer it, which
  spends indexer traffic and disk. Older scenes rarely appear in your indexers' RSS feeds, so use
  **Search all monitored** to look for them. A scene excluded while the studio was at Future Scenes
  stays out (see [Change the scope of a studio](#change-the-scope-of-a-studio)).
- **All Scenes is a one-way door.** Changing the scope back to Future Scenes does not undo it: a
  scene that is already wanted stays wanted.

**All Scenes asks you to confirm.** Choosing it opens a confirmation that states how many entities
the choice covers and what it costs: that Whisparr monitors every scene it lists that you do not
own and adds older scenes it has not excluded, that older scenes usually need **Search all
monitored**, and that changing the scope back does not undo it. Nothing is sent until you confirm,
and cancelling changes nothing.

Neither scope starts a search. Whisparr acquires what it wants on its own schedule, which is why
what you mark wanted is the cost to think about.

**The same two scopes are reachable from the Missing tab.** On a studio your Whisparr does not hold
yet, the tab's **Add to Whisparr...** panel offers them beside a row that only lists the catalogue.
They carry out the same gesture as the rows here, confirmation included. See
[Browse what you do not own](./missing.md).

### A performer

The menu offers one item, **Monitor**, and no scope. Monitoring a performer covers every scene
Whisparr lists for it, the same as **Monitor all scenes** for a studio. That item asks you to confirm,
because Whisparr then monitors the performer's whole catalogue.

## Turn monitoring off

**Unmonitor**, in the same menu.

It turns off monitoring and Whisparr's **Monitor New Items** for the entity, so Whisparr stops
adding and wanting new scenes. **It does not retract a scene that is already wanted**: that scene
stays monitored, and Whisparr can still download it. The row says so under its name. Unmonitoring
deletes nothing, in Cove or in Whisparr. A studio's date gate is left as it is.

To stop acquisition of a back catalogue you already marked wanted, open the entity's **Missing**
tab and select **Unmonitor all**. See
[Mark the whole list at once](./missing.md#mark-the-whole-list-at-once).

## Change the scope of a studio

The two scope rows stay in the menu once monitoring is on. Choosing one there changes the scope and
leaves the monitor flag alone.

The marked row is the scope the studio is actually set to, read from Whisparr's own answer each
time the page is opened.

**Changing to All Scenes later does not bring back older scenes.** While a studio is at Future
Scenes, Whisparr does not add a scene released before the date. It adds an exclusion for that scene
instead, with the reason "studio after date". Those exclusions stay when you change the scope to All
Scenes, so the older scenes stay out. To get them, remove those exclusions in Whisparr and refresh
the studio there.

While the studio is not monitored yet, the rows are the monitor gesture rather than a report, and no
row is marked.

## The three items that appear once Whisparr holds the entity

Once Whisparr holds the entity, **Add all missing**, **Reflect owned** and **Search all monitored**
appear in the menu, whether or not Whisparr monitors the entity. They appear in the order below. One
of the three, **Search all monitored**, is the only thing in Whisparr Sync that downloads. Its row
shows only its name.

**A refused press states its reason beneath the control.** Nothing is sent, nothing is changed and
no background job starts. See [What a refused press states](#what-a-refused-press-states).

### Add all missing

Adds every scene Cove holds that Whisparr does not, then links your files to them. Nothing is
downloaded.

The scenes are added **unmonitored**. You already own them, and Whisparr downloads a scene that is
monitored and has no file.

Cove reads the identifiers its own scenes carry for this studio or performer and offers each one to
Whisparr, one at a time. **A scene Whisparr already holds is left alone.** Whisparr answers that it
already has it, Cove counts it and nothing about it is changed: the item registers what is absent
and retracts nothing.

Only the scenes Cove can name are offered. A scene carrying no link in the namespace the connected
Whisparr identifies by is left out, because there is nothing to name it by.

Each registration carries the first quality profile Whisparr offers. It goes in the Whisparr root
folder matched to the Cove library folder that holds most of the studio's or performer's files. An
entity with no files goes in the first root folder Whisparr offers. Cove reads both when you press
the item, and reads them again when the work starts, because they are Whisparr's to change in
between. An instance offering neither is refused before anything is sent, and the control states
which one is absent. See [What a refused press states](#what-a-refused-press-states).

Once every scene has been offered, Cove asks Whisparr to re-read the entity's catalogue. That is how
a newly registered scene reaches Whisparr's own lists.

Then the same job does what **Reflect owned** does: it links the files you own to Whisparr's
entries, the new ones and the ones Whisparr already held.

The work runs in the background. Its progress and its result appear in Cove's job list, under the
entity's name, such as **[Whisparr Sync] Add all missing, Vixen**. The result says how many scenes
were registered, how many Whisparr already held and how many it refused, then gives the linking
counts. While it runs, the menu says it started. When it ends, the menu shows the
same result line, and the entity page reads Whisparr again.

### Reflect owned

Cove gives each file you already own a second name in a folder it keeps for that entry, inside your
own library folders, and tells Whisparr the entry lives there. Nothing is copied, nothing of yours
is renamed, and none of your files move. [Link the files you already own](./linking.md) has what
appears in those folders and what Whisparr's own file list shows afterwards.

It hands over only the scenes Whisparr already holds, and never adds one, so the scope you chose
stays in force. Cove finds each scene by its identifier in the metadata source Whisparr uses, moves
Whisparr's entry into that scene's folder, and records the files there against that entry. While
Whisparr is still reading the entity's catalogue, the run waits for that read to finish first.
[What a run tells you](./linking.md#what-a-run-tells-you) has the lines a run states when it waits
or leaves files out.

**It runs by itself when you turn monitoring on**, so turning monitoring on is one press and no
dialog. Press the item to run it again at any time. Monitoring a whole selection runs it too, once
per entity, inside the selection's own background job.

The work runs in the background. Its progress and its result appear in Cove's job list, under the
entity's name, such as **[Whisparr Sync] Reflect owned, Vixen**. While it runs, the menu says it
started, and when it ends, the menu shows the result line. Whisparr is asked to take the files in
one scene at a time.

Before anything is sent, the run checks the [setup](./settings.md#setup-check) again, because
Whisparr's settings can change after you press the item. If a check fails, nothing is sent, and the
run's line in Cove's job list names the check that failed. Over a selection that line does not
appear, for the reason [Monitor a whole selection](#monitor-a-whole-selection) gives.

### Search all monitored

**This is the one action in Whisparr Sync that downloads.** Everything else the extension does sets
flags in Whisparr and tells Whisparr where files you already own are.

Press it and Whisparr is asked to look for every scene it wants for this studio or performer, and to
download what it finds. It acts only on what the entity is already monitoring, so the scope you chose
when you turned monitoring on is what decides how much it covers. On an entity added with **Track
only**, it covers the scenes you monitored yourself. It changes no flag: an entity is
monitoring exactly what it was monitoring before you pressed it.

From one studio's or one performer's own menu it runs as soon as you press it. It is also offered
for a whole selection, where it asks you to confirm first, as
[Monitor a whole selection](#monitor-a-whole-selection) describes.

Cove learns only that Whisparr accepted the request, and shows nothing further. What Whisparr then
does with it is Whisparr's own: which indexers it asks, what it accepts and how long it takes are
its settings, and its own screens are where the result appears.

## Open the entity in Whisparr

Once Whisparr holds the studio or performer, the last item in the menu is **Open in Whisparr**.
Select it to open the entity's own page in Whisparr, in a new tab. The link uses the **Whisparr web
address** from the [settings](./settings.md#connection).

## Why the button or an item is unavailable

Cove decides the reason in this order and shows one reason, not several.

| What you see                                                                                                                         | What it means                                                                                                                                                                                             |
| ------------------------------------------------------------------------------------------------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| A sentence naming a setup check that failed.                                                                                         | A [setup check](./settings.md#setup-check) on the Whisparr Sync settings tab fails. The checklist there says what to change.                                                                              |
| No Whisparr instance is connected.                                                                                                   | Nothing is configured. Connect an instance on the Whisparr Sync settings tab.                                                                                                                             |
| Cove has no StashDB link for this studio, and your Whisparr finds studios only by StashDB. Link it to StashDB in Cove first.         | Your Whisparr looks entities up by one metadata source, StashDB or ThePornDB, and the message names it. Cove holds no link from that source for this entity. A link from the other source does not count. |
| This studio has more than one StashDB link, naming different studios. Keep the right one and remove the others, on its page in Cove. | Cove holds two links from the source your Whisparr uses naming different entities, so neither can be chosen. The message names the source.                                                                |
| Your account can't see this studio, so Cove left it alone.                                                                           | Your Cove account has no access to this entity, so nothing was sent to Whisparr for it.                                                                                                                   |
| Couldn't reach Whisparr. Check that it is running.                                                                                   | No answer came from your Whisparr. Cove asks again by itself for some minutes, and the button returns when Whisparr answers.                                                                              |
| Couldn't read this from Whisparr.                                                                                                    | The read failed. The button says so rather than falling back to its unmonitored appearance, because not knowing is a different fact from Whisparr monitoring nothing.                                     |
| Waiting for Whisparr to answer the last thing you asked for.                                                                         | A gesture is still on its way. Every item is disabled until it settles.                                                                                                                                   |

### What a refused press states

A reason divides into one of two surfaces, and which one it takes is decided by whether the entity
can be monitored here at all. A reason that leaves nothing to offer disables the control and speaks
in the control's own name. A reason that leaves the menu open speaks in a sentence beneath the
control.

The first six reasons above are the first kind. They are read when the page opens, so the control is
already disabled and already carrying its reason before you press anything.

Seven more reasons are the second kind. Each of them is one attempt not finishing rather than the
entity being unmonitorable, so the control stays pressable and fixing the instance and pressing
again is the whole remedy. Six of the seven change nothing: nothing is sent, and no background job
starts. The sixth is the one exception, and it says so.

| What was refused                                          | What you see                                                                                                                                           |
| --------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Whisparr offers no quality profile                        | Whisparr has no quality profile. Add one there and try again.                                                                                          |
| Whisparr offers no root folder                            | Whisparr has no root folder. Add one there and try again.                                                                                              |
| Whisparr declined, or a press did not reach it            | Whisparr would not do this. Nothing here was changed.                                                                                                  |
| Whisparr no longer holds the entry                        | Whisparr no longer holds this. Reload for its current state.                                                                                           |
| Whisparr's answer was larger than the extension can read  | Whisparr's answer was too large to read. Reload for its current state.                                                                                 |
| Whisparr took the change and does not report it           | Whisparr took the change but doesn't report it. Reload for its current state.                                                                          |
| Cove has no agreed Whisparr folder for the entity's files | Cove doesn't know where Whisparr keeps this folder. Enter its path under "Where Whisparr holds your folders" in Settings → Extensions → Whisparr Sync. |

Cove reads the quality profile before the root folder, so an instance offering neither names the
quality profile.

The first two arrive only in answer to a press. No read asks Whisparr for a quality profile or a
root folder, because only an action composes something to add. The third arrives on a press, and on
the read the page opens with when Whisparr answers that read without a state. On that read the control
stays pressable and the sentence appears in the menu when you open it, not beneath the control,
because you pressed nothing.

The fourth arrives on Search all monitored and on Add all missing, both of which are offered only on
an entry Whisparr was holding when the page opened. It is Whisparr answering that it holds nothing
under that entry, which is a different fact from Whisparr declining, so reloading the page is the
remedy rather than changing anything in Whisparr. The fifth arrives on any read or press, and it is
this extension's own limit rather than a fault in your instance: nothing in Whisparr needs changing,
and a later press may well be answered with less.

The sixth is the one that does not say nothing happened, and it arrives only after Whisparr accepted
a change. Cove reads the entity again straight afterwards, and this is what it reports when that read
does not show the change: the request was sent and accepted, so what Whisparr now holds is unknown
rather than unchanged. Reload the page to see the state Whisparr reports now. In a selection's
background run the same entity counts as failed, for the same reason: nothing establishes that it is
monitored.

The seventh arrives on a press that adds. The entity's files sit in a Cove library folder that is
not matched to one of your Whisparr's root folders, so Cove cannot say where Whisparr should keep
them. Enter the folder's path under "Where Whisparr holds your folders" in Settings → Extensions →
Whisparr Sync, then press again.

This applies to monitoring, unmonitoring and changing a scope as much as to the three items above.

**About the link:** Whisparr identifies against one metadata source, StashDB or ThePornDB, which you
choose in Whisparr. So which link an entity needs depends on the source your Whisparr uses. Studio
and performer pages already show the entity's link chips, so you can see there which links Cove
holds. If you run your own metadata provider address, set it under **Metadata provider endpoints**
in the [Settings reference](./settings.md).

## Monitor a whole selection

Select studios or performers in Cove's own lists, then press **Whisparr** in the
selection bar. Its rows are unavailable until every [setup check](./settings.md#setup-check)
passes.

A small popover opens, headed by the Whisparr mark, the product's name and how many entities you
selected. Each row draws a glyph and its own name:

- A studio selection is offered **Monitor new releases**, **Monitor all scenes**, **Unmonitor** and
  **Search all monitored**.
- A performer selection is offered **Monitor**, **Unmonitor** and **Search all monitored**.

**Add all missing** and **Reflect owned** are not offered for a selection. Add all missing is left
out because it has no Whisparr command behind it: Cove reads each entity's catalogue and registers
every scene you do not hold, one call per scene, so a selection multiplies a whole catalogue walk.
Reflect owned needs no row, because monitoring a selection runs it for every entity anyway. Both
remain available one entity at a time. Closing the overlay without choosing sends nothing.

A scope row sets that scope on every studio in the selection, including studios your Whisparr
already monitors.

What you choose runs as one background job. Its progress and its result for each entity appear in
Cove's job list, and it ends with Cove's own count of those results. The job list names the row you
chose and how many entities you selected, such as **[Whisparr Sync] Unmonitor, 12 studios**. An
entity Whisparr now monitors counts as succeeded. An entity Whisparr declined counts as failed, and
so does one whose answer was larger than the extension reads at once, and so does one whose change
Whisparr accepted and does not report. An entity passed over for a stated reason counts as skipped:
no Whisparr instance connected, no usable link, several conflicting links, Whisparr offering no
quality profile or no library root, or Whisparr no longer holding the entry. With **Show Whisparr
status** on, the selected cards read **Working** while the job runs. When it ends, the badges and
the count row above the cards are read again. With the badges off, nothing on the page changes.

An entity counts as succeeded only when Whisparr, read again after the change, says it monitors it,
and for a studio, at the scope you chose. An accepted request that left the entity unmonitored, or
a studio at another scope, counts as failed.

**Monitoring a selection also links the files Cove already holds**, for every entity in it. Before
it links, Cove checks the [setup](./settings.md#setup-check) again, once for the whole run, and
links nothing if a check fails. The monitoring already applied stays. Cove monitors every entity in the
selection first, then links them one at a time. Linking an entity waits, as Reflect owned does,
while Whisparr is still reading its catalogue. Every entity is already in Whisparr by then, so
Whisparr reads the later catalogues while Cove waits on the earlier ones. A selection of studios or
performers new to Whisparr can still keep the job running for hours.

**The job list does not tell you whether anything was linked.** Cove computes a run's closing line
from the per-entity counts alone, so the line Whisparr Sync composes about the linking step never
reaches it. The counts are the honest count of the monitoring: an entity Whisparr now monitors
counts as succeeded whether or not its files were linked. To see whether linking is happening, run
**Reflect owned** on one entity from its own menu, which shows the result line when the run ends.

**Unmonitor** over a selection leaves behind exactly what it leaves behind for one entity: it does not retract a scene that is already wanted.

**Monitor all scenes over a selection asks you to confirm**, the same way it does for one entity,
and the confirmation names how many entities you selected. **Monitor new releases** over a
selection asks too, because it adds any studio your Whisparr does not have yet and excludes every
older scene. **Monitor** over a performer selection asks the same way, without the sentence about
narrowing the scope, because a performer has no scope.
Cancelling any of them sends nothing.

**Search all monitored asks you to confirm too**, and it is the only row in this menu that makes
Whisparr download. The confirmation names how many entities you selected and states that searching
spends indexer traffic and disk. Cancelling sends nothing.

Cove sends the whole selection as **one search command**, not one per entity, and Whisparr carries it
out. Batching changes how many commands are sent, not how much searching happens: fifty entities cost
fifty entities' worth of indexer traffic either way, which is what the confirmation is for. An entity
the connected Whisparr does not hold is dropped before the command is sent and reported as skipped,
because one unknown id would otherwise fail the search for every entity in the selection.

One gesture takes at most 1000 entities. Select more and Cove refuses the whole gesture, states the
bound and changes nothing. Select fewer and repeat over the rest. A selection that lists every
entity of a kind reaches the bound on a library of any size, so this is a limit you meet in normal
use rather than an edge case.

## Permissions

- **Reading** whether Whisparr monitors an entity needs Cove's **Videos** view permission
  (`videos.read`). Every default read-only role holds it. A custom role that grants studio or
  performer viewing without it does not, and the button then says Cove could not read the state.
- **Changing** it, from the button or from the selection bar, needs permission to configure
  extensions. No default Viewer or Member role holds it.
- **Search all monitored** needs that same permission. It is the one action here that spends your
  bandwidth and your disk, so it is not reachable by a reader who cannot configure the extension.
