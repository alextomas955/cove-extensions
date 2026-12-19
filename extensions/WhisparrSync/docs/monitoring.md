---
id: monitoring
title: Monitor a studio or a performer
sidebar_position: 2
---

Whisparr Sync puts one Whisparr button on a studio page and a performer page in Cove. From it you
ask your Whisparr to monitor that studio or performer, to stop, and to change how much of its
catalog the monitor covers.

Connect an instance and pass the setup checks first. See the [Quick start](./quick-start).

## Monitor a studio

1. Open the studio's page in Cove.
2. In the row of buttons beside **Edit**, select the Whisparr button. It carries Whisparr's mark.
3. Select **Monitor new releases** or **Monitor all scenes**.
4. If you chose **Monitor all scenes**, read the confirmation, then select **Monitor all scenes**.

The button then has an accent-colored border, a faint accent tint behind the mark, and a tick in
the bottom corner. Cove also links the files you already own for the studio. See
[Link my files](#link-my-files).

The two rows are Whisparr's own two scopes:

| Row                      | Whisparr's scope | What it does                                                                        |
| ------------------------ | ---------------- | ----------------------------------------------------------------------------------- |
| **Monitor new releases** | Future Scenes    | Monitors scenes released from the moment you press it. Excludes every older scene.  |
| **Monitor all scenes**   | All Scenes       | Monitors every scene Whisparr lists that you do not own, and adds older scenes too. |

**Monitor new releases excludes the back catalog for good.** Whisparr adds an exclusion for every
scene released before the date instead of adding the scene, and switching to all scenes later does
not remove those exclusions. The row says so under its name. See
[Older scenes of a studio do not appear](./troubleshooting#older-scenes-of-a-studio-do-not-appear).

**Monitor all scenes monitors the back catalog.** When Whisparr next reads the studio it adds
older scenes it has not excluded, and with its **Monitor New Items** setting on it monitors each
one. On a studio Whisparr already lists scenes for, Cove also monitors every listed scene you do not
own, after linking the files you do own. A monitored scene downloads when your indexers offer it,
which spends indexer traffic and disk. Older scenes rarely appear in your indexers' RSS feeds, so
use [Search all monitored](#search-all-monitored) to look for them. Changing the scope back to
**Monitor new releases** does not undo it: a scene that is already wanted stays wanted. The
confirmation states all of this, and for a selection how many entities the choice covers.
Cancelling changes nothing.

Neither scope starts a search. Whisparr acquires what it wants on its own schedule. If **Search on
Add** is on for the studio in Whisparr, monitoring it from Cove turns that setting off.

On a studio your Whisparr already holds, turning monitoring on asks Whisparr to read its catalog
straight away, as adding one does. The row you choose sets its scope at the same time. A date gate
the studio already has is kept when you choose **Monitor new releases**.

The same two rows are on the studio's **Missing** tab, under **Add to Whisparr…**, for a studio
your Whisparr does not hold yet. See [Browse what you do not own](./missing).

## Monitor a performer

1. Open the performer's page in Cove.
2. In the row of buttons beside **Edit**, select the Whisparr button.
3. Select **Monitor**.
4. Read the confirmation, then select **Monitor**.

A performer has no scope. Monitoring a performer covers every scene Whisparr lists for it, the same
as **Monitor all scenes** for a studio, so it asks you to confirm. It starts no search, and turns
off **Search on Add** for the performer in Whisparr.

## Turn monitoring off

1. On the studio's or performer's page, select the Whisparr button.
2. Select **Unmonitor**.

It turns off monitoring and Whisparr's **Monitor New Items** for the entity, so Whisparr stops
adding and wanting new scenes. **It does not retract a scene that is already wanted**: that scene
stays monitored, and Whisparr can still download it. The row says so under its name. Unmonitoring
deletes nothing, in Cove or in Whisparr. A studio's date gate is left as it is.

To stop acquisition of a back catalog you already marked wanted, open the entity's **Missing**
tab and select **Unmonitor all listed**. See
[Mark the whole list at once](./missing#mark-the-whole-list-at-once).

## Change the scope of a studio

The two scope rows stay in the menu once monitoring is on. Choosing one there changes the scope and
leaves the monitor flag alone. The marked row is the scope the studio is set to, read from Whisparr
each time the page is opened. While the studio is not monitored, no row is marked.

## Read the button

The button reads the state from Whisparr each time you open the page. While that read is on its way
the button is dimmed and cannot be pressed. Once Whisparr answers:

- **Not monitored:** a plain border and the mark.
- **Monitored:** an accent-colored border, a faint accent tint behind the mark, and a tick in the
  bottom corner.

When Whisparr answers the read with a reason instead of a state, the button names the status as
unknown rather than as not monitored.

The button has no visible label. Its accessible name says whether Whisparr has the entity and
whether it monitors it: **Whisparr: Not added**, **Whisparr: Unmonitored**, **Whisparr: Monitored**,
**Whisparr: Unknown** or **Whisparr: Not connected**. Hover the button to read the same text. In
the menu, arrow keys move between items and Escape closes it.

When the button can do nothing, its menu opens with only the reason. With no Whisparr instance
connected, that reason is _Whisparr is not connected. Connect it in Settings → Extensions → Whisparr
Sync._, with a link to the settings tab.

A studio or performer added with **Add without monitoring** on the Missing tab looks not monitored,
because Whisparr wants none of its scenes. Its name is **Whisparr: Unmonitored**. Its menu offers to
monitor it, **Add my scenes**, **Link my files** and **Search all monitored**. It does not offer
**Unmonitor**.

When an item is unavailable, its name gives the reason. See
[The Whisparr button or one of its items is unavailable](./troubleshooting#the-whisparr-button-or-one-of-its-items-is-unavailable).

## The three items that appear once Whisparr holds the entity

Once Whisparr holds the entity, **Add my scenes**, **Link my files** and **Search all monitored**
appear in the menu, whether or not Whisparr monitors the entity. Each runs in the background. While
it runs, the menu says _The job started. Follow it in Settings → Operations → Jobs._, and when it ends, the menu
shows the result line. Its progress and result also appear in **Settings → Operations → Jobs**.

A press that is refused states its reason beneath the control. See
[A press is refused with a sentence beneath the control](./troubleshooting#a-press-is-refused-with-a-sentence-beneath-the-control).

### Add my scenes

Adds every scene Cove holds that Whisparr does not, then links your files to them. Nothing is
downloaded.

- The scenes are added **unmonitored**. You already own them, and Whisparr downloads a scene that is
  monitored and has no file.
- **A scene Whisparr already holds is left alone.** Cove counts it and changes nothing about it.
- Only the scenes Cove can name are added. A video with no ID from the metadata source your
  Whisparr uses is left out.
- Each scene added carries the first quality profile Whisparr offers. It goes in the Whisparr root
  folder matched to the Cove library folder that holds most of the entity's files, or in the first
  root folder Whisparr offers when the entity has no files. Cove reads both when you press the item,
  and again when the work starts.

Once every scene has been added, Cove asks Whisparr to re-read the entity's catalog, then does
what **Link my files** does. The job carries the entity's name, such as **[Whisparr Sync] Add my
scenes, Vixen**. The result says how many scenes were added to Whisparr and how many were already
there, and how many Whisparr refused when it refused any, then gives the linking counts. When it
ends, the entity page reads Whisparr again.

### Link my files

Cove gives each file you already own a second name in a folder it keeps for that entry, inside your
own library folders, and tells Whisparr the entry lives there. Nothing is copied, nothing of yours
is renamed, and none of your files move. [Link the files you already own](./linking) has what
appears in those folders and what a run tells you.

It hands over only the scenes Whisparr already holds, and never adds one, so the scope you chose
stays in force. While Whisparr is still reading the entity's catalog, the run waits for that read
to finish first.

**It runs by itself when you turn monitoring on**, so turning monitoring on is one press. Press the
item to run it again at any time. Whisparr is asked to import the files one scene at a time.
The job carries the entity's name, such as **[Whisparr Sync] Link my files, Vixen**.

### Search all monitored

**This is the one action on this menu that downloads.** Whisparr is asked to look for every scene it
wants for this studio or performer, and to download what it finds. It acts only on what the entity
is already monitoring, so the scope you chose decides how much it covers. On an entity added with
**Add without monitoring**, it covers the scenes you monitored yourself. It changes no flag.

From one entity's menu it runs as soon as you press it. Cove learns only that Whisparr accepted the
request. Which indexers Whisparr asks, what it accepts and how long it takes are Whisparr's own
settings, and its own screens show the result.

## Open the entity in Whisparr

Once Whisparr holds the studio or performer, the last item in the menu is **Open in Whisparr**.
Select it to open the entity's own page in Whisparr, in a new tab. The link uses the **Whisparr web
address** from the [settings](./settings#connection).

## Monitor a whole selection

1. In Cove's studios or performers list, select the entities.
2. In the selection bar, select **Whisparr**.
3. Select a row.
4. If a confirmation opens, read it, then confirm.

The popover is headed by the Whisparr mark and how many entities you selected. Until every setup
check passes, it shows only the reason and **Close**.

- A studio selection is offered **Monitor new releases**, **Monitor all scenes**, **Unmonitor** and
  **Search all monitored**.
- A performer selection is offered **Monitor**, **Unmonitor** and **Search all monitored**.

Every row except **Unmonitor** asks you to confirm. **Monitor new releases** asks too, because it
adds any studio your Whisparr does not have yet and excludes every older scene. **Search all
monitored** is the only row that makes Whisparr download, and Cove sends it as one search command
for the whole selection. One command still costs each entity's worth of indexer traffic, which is
what the confirmation is for. An entity the connected Whisparr does not hold is dropped before the
command is sent and reported as skipped, because one unknown entity would fail the search for all
of them. Cancelling or closing the popover sends nothing.

A scope row sets that scope on every studio in the selection, including studios your Whisparr
already monitors. **Unmonitor** leaves behind what it leaves behind for one entity.

**Add my scenes** and **Link my files** are not offered for a selection. Add my scenes walks a
whole catalog one scene at a time, so a selection would multiply that walk. Link my files needs no
row, because monitoring a selection runs it for every entity. Both remain available one entity at a
time.

What you choose runs as one background job, named in **Settings → Operations → Jobs** for the row and the count,
such as **[Whisparr Sync] Unmonitor, 12 studios**. Its result line counts the entities, such as
_2 performers unmonitored, 1 failed._ It ends with Cove's count of results:

- **Succeeded:** Whisparr, read again after the change, says it monitors the entity, and for a
  studio, at the scope you chose.
- **Failed:** Whisparr declined, its answer was too large to read, or it accepted the change and
  does not report it. An accepted request that left the entity unmonitored, or a studio at another
  scope, counts as failed.
- **Skipped:** passed over for a stated reason, such as no instance connected, no usable link,
  several conflicting links, no quality profile or root folder in Whisparr, or Whisparr no longer
  holding the entry.

With **Show Whisparr status** on, the selected cards read **Working** while the job runs, and the
badges and count row are read again when it ends. With the badges off, nothing on the page changes.

Cove monitors every entity in the selection first, then links them one at a time. Linking an entity
waits while Whisparr is still reading its catalog, so a selection of studios or performers new to
Whisparr can keep the job running for hours. The job's counts do not say whether files were linked.
See [A job result does not say whether files were linked](./troubleshooting#a-job-result-does-not-say-whether-files-were-linked).

One gesture takes at most 1000 entities. Select more and Cove changes nothing. See
[A selection is refused](./troubleshooting#a-selection-is-refused).

## Permissions

- **Reading** whether Whisparr monitors an entity needs Cove's **Videos** view permission
  (`videos.read`). Every default read-only role holds it. A custom role that grants studio or
  performer viewing without it does not, and the button's menu then says _Cove could not read the
  Whisparr status. Reload the page to try again._
- **Changing** it, from the button or from the selection bar, needs permission to configure
  extensions. No default Viewer or Member role holds it.
- **Search all monitored** needs that same permission. It is the one action here that spends your
  bandwidth and your disk, so it is not reachable by a reader who cannot configure the extension.
