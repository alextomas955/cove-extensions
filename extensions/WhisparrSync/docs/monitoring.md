---
id: monitoring
title: Monitor a studio or a performer
sidebar_position: 2
---

A Whisparr button on each studio and performer page in Cove tells Whisparr to monitor it. Whisparr
then downloads its scenes when your indexers offer them.

Connect Whisparr and pass the setup checks first. See the [Quick start](./quick-start).

## Monitor a studio

1. Open the studio's page in Cove.
2. In the row of buttons beside **Edit**, select the Whisparr button. It carries Whisparr's mark.
3. Select a row:

   | Row                      | What Whisparr does                                                                           |
   | ------------------------ | -------------------------------------------------------------------------------------------- |
   | **Monitor new releases** | Monitors scenes released from now on. Puts every older scene on its exclusion list.          |
   | **Monitor all scenes**   | Monitors every scene you do not own, new and older, except the scenes on its exclusion list. |

4. Read the confirmation, then select the same label again.

The button gains a tick, and a line under it says, for example, _Monitored: all scenes._ Cove also
starts a job that [links the files you own](#link-my-files) for the studio. If the job leaves
something undone, the line shows its result. See [A job says some files were not
linked](./troubleshooting#a-job-says-some-files-were-not-linked).

- **Monitor new releases excludes the older scenes for good.** Selecting **Monitor all scenes** later
  does not bring them back. See [Older scenes of a studio do not
  appear](./troubleshooting#older-scenes-of-a-studio-do-not-appear).
- **Monitor all scenes can download many scenes.** Selecting **Monitor new releases** later does not
  stop the older ones.
- Neither row starts a search, and older scenes rarely come up by themselves. To get them now, select
  [Search all monitored](#search-all-monitored).
- If the linking job stops early, select **Monitor all scenes** again. The job also monitors the older
  scenes.
- If **Search on Add** is on for the studio in Whisparr, Cove turns it off.

To change what is monitored, select the other row in the same menu. The marked row is what Whisparr
uses now.

## Monitor a performer

1. Open the performer's page in Cove.
2. In the row of buttons beside **Edit**, select the Whisparr button.
3. Select **Monitor**.
4. Read the confirmation, then select **Monitor**.

This covers every scene of the performer, as **Monitor all scenes** does for a studio. If the linking
job stops early, use [Monitor all listed](./missing#mark-the-whole-list-at-once) on the **Missing**
tab to monitor the other scenes.

## Turn monitoring off

1. On the studio's or performer's page, select the Whisparr button.
2. Select **Unmonitor**.

Whisparr stops adding and wanting new scenes. Nothing is deleted. **A scene that is already monitored
stays monitored, and can still download.** To stop those too, open the **Missing** tab and select
[Unmonitor all listed](./missing#mark-the-whole-list-at-once).

## Read the button

Hover over the button to read its state. Whisparr is asked each time you open the page.

| Name                                  | What it means                                                             |
| ------------------------------------- | ------------------------------------------------------------------------- |
| **Whisparr: Not added**               | Whisparr does not have the studio or performer.                           |
| **Whisparr: Unmonitored**             | Whisparr has it and does not monitor it.                                  |
| **Whisparr: Monitored, new releases** | Whisparr monitors the studio at **Monitor new releases**.                 |
| **Whisparr: Monitored, all scenes**   | Whisparr monitors the studio at **Monitor all scenes**.                   |
| **Whisparr: Monitored**               | Whisparr monitors the performer.                                          |
| **Whisparr: Unknown**                 | Cove could not read the state. Open the menu for the reason.              |
| **Whisparr: No usable ID**            | Cove has no ID, or more than one, from the metadata source Whisparr uses. |
| **Whisparr: Not connected**           | No Whisparr is connected.                                                 |

When a row is unavailable or the menu shows only a message, see [The Whisparr button or one of its
items is unavailable](./troubleshooting#the-whisparr-button-or-one-of-its-items-is-unavailable).

## Add, link and search

These rows are in the menu once Whisparr has the studio or performer, monitored or not. **Open in
Whisparr**, the last row, opens its page in Whisparr in a new tab.

**Add my scenes** and **Link my files** run as jobs, such as **[Whisparr Sync] Link my files,
Northwind Films**. A line under the button shows the result. It is also in **Settings → Operations →
Jobs**.

### Add my scenes

Adds the scenes you have in Cove and Whisparr does not, then links your files to them. Nothing is
downloaded.

- The scenes are added unmonitored, with the [Quality profile](./settings#quality-profile) from the
  settings, in the [Whisparr root folder that holds most of the
  files](./settings#which-root-folder-an-add-uses).
- A scene Whisparr already has does not change.
- A scene you excluded in Whisparr stays excluded.
- A video with no ID from the metadata source Whisparr uses is left out.

The result counts the scenes, such as _120 scenes added, 30 already in Whisparr, 4 refused by
Whisparr._ [What the sync result says](./settings#what-the-sync-result-says) explains the figures.

### Link my files

Tells Whisparr which of its scenes you have. It adds no scene, moves none of your files and downloads
nothing. [Link the files you already own](./linking) explains how it works.

It runs by itself when you start monitoring and when you change a studio to **Monitor all scenes**. Select
it to run it again, for example after you add files.

### Search all monitored

**This is the only row that starts a search.** Whisparr looks for every scene it monitors for the
studio or performer, and downloads what it finds. That can include better files for scenes you have,
when the quality profile allows upgrades. It asks you to confirm first.

Cove then says _Whisparr is searching for the monitored scenes._ Whisparr's own screens show what it
finds.

## Monitor a whole selection

1. In Cove's studios or performers list, select the studios or performers.
2. In the selection bar, select **Whisparr**.
3. Select a row.
4. If a confirmation opens, read it, then confirm.

The rows are the same as on one page, without **Add my scenes** and **Link my files**. Every row
except **Unmonitor** asks you to confirm. A selection takes at most 1,000. See [A selection is
refused](./troubleshooting#a-selection-is-refused).

Your choice runs as one job, such as **[Whisparr Sync] Unmonitor, 12 studios**, in **Settings →
Operations → Jobs**. If you are still on the page, the panel opens again with the result after every
**Search all monitored**, and when something was not done.

The result counts the studios or performers, such as _1 studio unmonitored, 2 already unmonitored, 2
skipped._

| The result says           | What it means                                                                                                                                           |
| ------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------- |
| refused by Whisparr       | Whisparr did not accept the change. The reason is in Whisparr, under **System → Log Files**.                                                            |
| not confirmed by Whisparr | Whisparr gave no clear answer. It can have made the change.                                                                                             |
| skipped                   | Cove sent nothing. For example, there is no usable ID, no root folder for the files, or, for **Unmonitor** and **Search all monitored**, no such entry. |

- A monitoring job also links your files, after all the monitoring. The job list counts that as one
  more item. For studios new to Whisparr, this can take hours.
- If the result says _Some scene lists could not be read._, select the row again.

## Permissions

- Reading the state needs Cove's **Videos** view permission (`videos.read`).
- Every row that changes Whisparr needs permission to configure extensions
  (`extensions.configure`). Without it, the menu shows only the state, and the selection bar has no
  Whisparr button.
