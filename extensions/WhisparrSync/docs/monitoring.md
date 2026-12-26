---
id: monitoring
title: Monitor a studio or a performer
sidebar_position: 2
---

Whisparr Sync puts one Whisparr button on a studio page and a performer page in Cove. From it you
ask Whisparr to monitor that studio or performer, to stop, and to change how much of its
catalog the monitor covers.

Connect an instance and pass the setup checks first. See the [Quick start](./quick-start).

## Monitor a studio

1. Open the studio's page in Cove.
2. In the row of buttons beside **Edit**, select the Whisparr button. It carries Whisparr's mark.
3. Select **Monitor new releases** or **Monitor all scenes**.
4. Read the confirmation, then select the same label again to confirm.

The button then has an accent-colored border and a tick in the bottom corner, and a line under it
says, for example, _Monitored: all scenes._ Cove also starts a job that links the files you already
own for the studio. See [Link my files](#link-my-files).

When the job ends well, the line does not change. When it stopped or left something undone, the line
shows its result. [A job says some files were not
linked](./troubleshooting#a-job-says-some-files-were-not-linked) says what each line means.

If the line says _Cove could not finish the change. Try again._, select the row again, even when the
button already shows the studio as monitored. Cove got no answer, so the job that links your files
may not have started.

The two rows differ in the scenes Whisparr monitors:

| Row                      | What it does                                                                        |
| ------------------------ | ----------------------------------------------------------------------------------- |
| **Monitor new releases** | Monitors scenes released from the moment you select it. Excludes every older scene. |
| **Monitor all scenes**   | Monitors every scene Whisparr has that you do not own, and adds older scenes too.   |

**Monitor new releases excludes the back catalog for good.** Whisparr adds each older scene it does
not have to its exclusion list, and selecting **Monitor all scenes** later does not remove it. An
older scene that Whisparr already monitors can still download. The row says that older scenes go on
the exclusion list, and the confirmation says the rest. See
[Older scenes of a studio do not appear](./troubleshooting#older-scenes-of-a-studio-do-not-appear).

**Monitor all scenes monitors the back catalog.** When Whisparr next reads the studio it adds older
scenes it has not excluded, and with its **Monitor New Items** setting on it monitors each one. On a
studio Whisparr already has scenes for, Cove also monitors every one of them you do not own, after
linking the files you do own. The **Link my files** job does both. If it stops early, select
**Monitor all scenes** again. For a selection, do the same when the result says _Some scene lists
could not be read._ A monitored scene downloads when your indexers offer it, which spends indexer
traffic and disk. Older scenes rarely appear in your indexers' RSS feeds, so select [Search all
monitored](#search-all-monitored) to get them now. Selecting **Monitor new releases** later does not
undo it: a scene that is already wanted stays wanted. The confirmation says that new and older
scenes download when your indexers offer them, that excluded scenes stay excluded, and that
**Monitor new releases** does not stop the older ones. Select **Cancel** and nothing changes.

Neither scope starts a search. Whisparr acquires what it wants on its own schedule. If **Search on
Add** is on for the studio in Whisparr, monitoring it from Cove turns that setting off.

On a studio Whisparr already has, turning monitoring on asks Whisparr to read its catalog
straight away, as adding one does. The row you choose sets its scope at the same time. A date gate
the studio already has is kept when you choose **Monitor new releases**.

The same two rows are on the studio's **Missing** tab, under **Add to Whisparr…**, for a studio
Whisparr does not have yet. See [Browse what you do not own](./missing).

## Monitor a performer

1. Open the performer's page in Cove.
2. In the row of buttons beside **Edit**, select the Whisparr button.
3. Select **Monitor**.
4. Read the confirmation, then select **Monitor**.

A performer has no scope. Monitoring a performer covers every scene Whisparr has for it, the same
as **Monitor all scenes** for a studio, so it asks you to confirm. It starts no search, and turns
off **Search on Add** for the performer in Whisparr. If the **Link my files** job it starts stops
early, use [Monitor all listed](./missing#mark-the-whole-list-at-once) on the **Missing** tab to
monitor the remaining scenes.

## Turn monitoring off

1. On the studio's or performer's page, select the Whisparr button.
2. Select **Unmonitor**.

It turns off monitoring and Whisparr's **Monitor New Items** for the entity, so Whisparr stops
adding and wanting new scenes. **It does not retract a scene that is already wanted**: that scene
stays monitored, and Whisparr can still download it. The row says so under its name. Unmonitoring
deletes nothing, in Cove or in Whisparr. A studio's date gate is left as it is. If you removed the
entity in Whisparr after the page opened, the menu says _This is no longer in Whisparr. Reload the
page._

**Unmonitor** is in the menu only while Whisparr monitors the entity. It asks nothing. The menu stays
open, says _Whisparr stopped monitoring this studio._ and shows the rows that start monitoring again.

To stop acquisition of a back catalog you already marked wanted, open the entity's **Missing**
tab and select **Unmonitor all listed**. See
[Mark the whole list at once](./missing#mark-the-whole-list-at-once).

## Change the scope of a studio

The two scope rows stay in the menu once monitoring is on. Selecting one there changes the scope
and leaves the monitor flag alone. **Monitor all scenes** also monitors the scenes Whisparr already
has that you do not own, as it does when you turn monitoring on. Both rows ask you to confirm first.
Once Whisparr accepts the change, a line under the button says, for example, _Monitored: new
releases._ The marked row is the scope the studio is set to, read from Whisparr each time the page is
opened. While the studio is not monitored, the rows carry no mark.

## Read the button

The button reads the state from Whisparr each time you open the page. While that read is on its way
the button shows a spinner and says _Cove is waiting for Whisparr._ Once Whisparr answers:

- **Not monitored:** a plain border and the mark.
- **Monitored:** an accent-colored border, a faint accent tint behind the mark, and a tick in the
  bottom corner.

When the read does not find out the state, the button names the status as unknown rather than as
not monitored.

The button has no visible label. Its accessible name says whether Whisparr has the entity and
whether it monitors it:

| Name                                  | What it means                                                        |
| ------------------------------------- | -------------------------------------------------------------------- |
| **Whisparr: Not added**               | Whisparr does not have the entity.                                   |
| **Whisparr: Unmonitored**             | Whisparr has the entity and does not monitor it.                     |
| **Whisparr: Monitored, new releases** | Whisparr monitors the studio at **Monitor new releases**.            |
| **Whisparr: Monitored, all scenes**   | Whisparr monitors the studio at **Monitor all scenes**.              |
| **Whisparr: Monitored**               | Whisparr monitors the performer.                                     |
| **Whisparr: Unknown**                 | Cove does not know the state. See below.                             |
| **Whisparr: No usable ID**            | Cove has no ID Whisparr can find the entity by, so it was not asked. |
| **Whisparr: Not connected**           | No Whisparr is connected.                                            |

Hover over the button to read the same text. The menu's heading also shows the state, such as
**Unmonitored**, when Whisparr was asked for it. In the menu, the arrow keys move between rows,
including unavailable ones, so a screen reader reads each reason. Escape, Tab, or a selection outside
the menu, closes it. When the message above the rows has a link, press Shift+Tab to reach it.

The button is named **Whisparr: Unknown** in three cases. Open the menu to read which one applies:

- Cove could not reach Whisparr.
- Whisparr answered, and the answer did not say whether it has the entity or monitors it.
- Cove's own read failed, so it is not known whether Whisparr was asked.

In each case the panel holds a box with the problem, and no rows. When a new read can answer
differently, the box offers **Try again**, which reads the setup and the entity again. A read your Cove
role is not allowed to make has no box: see [Permissions](#permissions).

When the button can do nothing, its menu opens with only the reason. With no Whisparr instance
connected, that reason is _Whisparr is not connected. Connect it in Settings → Extensions → Whisparr
Sync._ The path is a link to the settings tab when your Cove account can open Cove's settings.

A studio or performer added with **Add without monitoring** or **Add all scenes to Whisparr** on the
Missing tab looks not monitored, because Whisparr does not monitor the entity itself. Its name is
**Whisparr: Unmonitored**. Its menu offers to monitor it, **Add my scenes**, **Link my files** and
**Search all monitored**.

When a row is unavailable, it shows the reason. See
[The Whisparr button or one of its items is unavailable](./troubleshooting#the-whisparr-button-or-one-of-its-items-is-unavailable).

## The three items that appear once Whisparr has the entity

Once Whisparr has the entity, **Add my scenes**, **Link my files** and **Search all monitored**
appear in the menu, whether or not Whisparr monitors the entity. Each row states what it does.

**Add my scenes** and **Link my files** each run as a background job, and the menu closes when you
select one. A line under the button then says what happens:

- _The job waits for other jobs. Its result will be in Settings → Operations → Jobs._ Cove runs other
  jobs first.
- _The job is running. Its result will be in Settings → Operations → Jobs._
- The job's own result, when it ends.

Open the menu to read the same line there. The progress and the result also appear in **Settings →
Operations → Jobs**.

A request that is refused states its reason under the control. See
[An action is refused with a sentence under the control](./troubleshooting#an-action-is-refused-with-a-sentence-under-the-control).

### Add my scenes

Adds the scenes Cove has that Whisparr does not, then links your files to them. Nothing is
downloaded.

- The scenes are added **unmonitored**. You already own them, and Whisparr downloads a scene that is
  monitored and has no file.
- **A scene Whisparr already has is left alone.** Cove counts it and changes nothing about it.
- **A scene you excluded in Whisparr is left out** and stays excluded. A scene Whisparr excluded
  itself because of its release date is added, even if you excluded one of its performers or tags in
  Whisparr.
- Only the scenes Cove can name are added. A video with no ID from the metadata source Whisparr
  uses is left out.
- Each scene is added with the [Quality profile](./settings#quality-profile) from the settings, in
  the Whisparr root folder that holds most of the entity's files. See [Which root folder an add
  uses](./settings#which-root-folder-an-add-uses). Cove reads both when you select the row, and
  again when the work starts.

Once every scene has been added, Cove asks Whisparr to re-read the entity's catalog, then does what
**Link my files** does. The job carries the entity's name, such as **[Whisparr Sync] Add my scenes,
Northwind Films**. The result says how many scenes were added, how many were already in Whisparr, how many you
excluded in Whisparr, how many Whisparr refused, and for how many Whisparr gave no answer. A count
of zero is left out, such as _120 scenes added, 30 already in Whisparr, 4 refused by Whisparr._ When
no scene was added, the result starts with _Nothing was added._, or with _0 scenes added_ when Whisparr
gave no answer for some. Then it gives the linking counts.
When it ends, the entity page reads Whisparr again.

### Link my files

Cove gives each file you already own a second name in a folder it keeps for that scene, inside your
own library paths, and tells Whisparr the scene is there. Nothing is copied, nothing of yours
is renamed, and none of your files move. [Link the files you already own](./linking) has what
appears in those folders and what a run tells you.

It hands over only the scenes Whisparr already has, and never adds one, so the scope you chose
stays in force. While Whisparr is still reading the entity's catalog, the run waits for that read
to finish first.

**It runs by itself when you turn monitoring on, and when you change a studio to Monitor all
scenes.** Select the row to run it again at any time. Whisparr is asked to import the files one
scene at a time. A file Whisparr already has is not imported again.

At the end of the run, Cove shows the performers of the studio's or performer's scenes on Whisparr's
**Performers** page. It does not monitor them. By default these are the performers in the scenes you
have. [Performers in the linked scenes](./linking#performers-in-the-linked-scenes) says which ones
the other choices show.

The job carries the entity's name, such as **[Whisparr Sync] Link my files, Northwind Films**.

### Search all monitored

**This is the one action on this menu that downloads.** Whisparr is asked to look for every scene it
wants for this studio or performer, and to download what it finds. It acts only on what the entity
is already monitoring, so the scope you chose decides how much it covers. On an entity added with
**Add without monitoring**, it covers the scenes you monitored yourself. It changes no flag.

From one entity's menu it asks you to confirm first, because it downloads. That can include better
files for scenes you have, when the quality profile allows upgrades. Cove learns only that Whisparr
accepted the request, and says _Whisparr is searching for the monitored scenes._ Which indexers
Whisparr asks, what it accepts and how long it takes are Whisparr's own settings, and its own
screens show the result.

## Open the entity in Whisparr

Once Whisparr has the studio or performer, the last row in the menu is **Open in Whisparr**.
Select it to open the entity's own page in Whisparr, in a new tab. The link uses the **Whisparr web
address** from the [settings](./settings#connection).

## Monitor a whole selection

1. In Cove's studios or performers list, select the entities.
2. In the selection bar, select **Whisparr**.
3. Select a row.
4. If a confirmation opens, read it, then confirm.

The panel opens under the **Whisparr** button and is headed by the Whisparr mark. While Cove checks
the setup, it says _Checking the Whisparr Sync setup_ and the rows cannot be selected. If a setup
check fails, it shows only the reason and **Close**. Each row states what it does.

- A studio selection is offered **Monitor new releases**, **Monitor all scenes**, **Unmonitor** and
  **Search all monitored**.
- A performer selection is offered **Monitor**, **Unmonitor** and **Search all monitored**.

Every row except **Unmonitor** asks you to confirm. The heading names the row and the selection,
such as **Monitor new releases of 12 studios**. **Monitor new releases** asks too, because it adds
any studio Whisparr does not have yet and excludes older scenes. **Search all monitored** is the
only row that makes Whisparr search, and Cove sends it as one search command for the whole
selection. One command still costs each entity's worth of indexer traffic. An entity Whisparr does
not have is dropped before the command is sent and reported as skipped, because one unknown entity
would fail the search for all of them. If you select **Cancel**, or close the panel with Escape,
nothing is sent.

A scope row sets that scope on every studio in the selection, including studios Whisparr already
monitors. **Unmonitor** leaves behind what it leaves behind for one entity.

**Add my scenes** and **Link my files** are not offered for a selection. Monitoring a selection
links the files of every entity in it. To add your scenes, open each entity's own page.

What you choose runs as one background job, named in **Settings → Operations → Jobs** for the row
and the count, such as **[Whisparr Sync] Unmonitor, 12 studios**. Its result line counts the
entities, such as _1 studio unmonitored, 2 already unmonitored, 2 skipped._ **Search all monitored**
ends with, for example, _Whisparr is searching for the monitored scenes of 3 studios._ Cove checks
the setup again when the job starts. If a check fails, nothing is changed and the result says which
one. After every **Search all monitored**, the panel opens again with that line when the job ends, if you
are still on the same page. It also opens when an entity failed or was skipped, or when the job could
not link your files or monitor the older scenes.
The job ends with Cove's count of results:

- **Succeeded:** Whisparr, read again after the change, says it monitors the entity, and for a
  studio, at the scope you chose. An entity that was already in the state you asked for also counts
  here, although nothing was sent for it.
- **Failed:** Whisparr refused or did not answer, its answer was too large to read, Cove could not
  read which metadata source it uses, or it accepted the change and does not report it. An accepted
  request that left the entity unmonitored, or a studio at another scope, counts as failed. The
  result line counts a refusal as _refused by Whisparr_ and the others as _not confirmed by
  Whisparr_.
- **Skipped:** passed over for a stated reason, such as no instance connected, an entity your Cove
  account cannot see, no usable ID, more than one ID, no quality profile Cove can use, no Whisparr
  root folder for its files, or, for **Unmonitor** and **Search all monitored**, an entity Whisparr
  does not have.

Monitoring a selection counts the linking of your files as one more result. It fails when the job could
not link a file or monitor the older scenes, and it is skipped when no entity was monitored.

With **Show Whisparr status** on, the selected cards read **Working** while the job runs, and the
badges and count row are read again when it ends. With the badges off, nothing on the page changes.

Cove monitors every entity in the selection first, then links them one at a time. Linking an entity
waits while Whisparr is still reading its catalog, so a selection of studios or performers new to
Whisparr can keep the job running for hours. The job's result line says what was linked, after the
count of entities.

A selection takes at most 1000 entities. With more selected, the panel says _Too many studios
selected. Select 1,000 or fewer._ and offers no row. See [A selection is
refused](./troubleshooting#a-selection-is-refused).

## Permissions

- **Reading** whether Whisparr monitors an entity needs Cove's **Videos** view permission
  (`videos.read`). Every default read-only role holds it. A custom role that grants studio or
  performer viewing without it does not, and the button's menu then says _Your Cove account cannot
  read Whisparr status. It needs the Videos view permission._ The menu offers no **Try again**,
  because reading again needs the same permission.
- **Changing** it, from the button or from the selection bar, needs permission to configure
  extensions. No default Viewer or Member role holds it. Without it, the button's menu has no rows
  that change anything. It shows the state and a monitored studio's scope, and says _Your Cove account
  cannot change Whisparr. It needs permission to configure extensions._ The selection bar offers no
  Whisparr button.
- **Search all monitored** needs that same permission. It is the one action here that spends your
  bandwidth and your disk, so it is not reachable by a reader who cannot configure the extension.
