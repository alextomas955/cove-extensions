---
id: scenes
title: Control one scene, or a selection of scenes
sidebar_position: 6
---

Whisparr Sync adds a **Whisparr** tab to a scene's page in Cove. The tab shows what Whisparr has for
that scene, with buttons to add, monitor, search for or exclude it. A Whisparr button in the videos
selection bar does the same for every scene you selected.

Connect an instance first. See the
[Settings reference](./settings).

## Where the tab is

In the row of tabs on a scene's own page, beside Cove's own tabs. It is named **Whisparr**.

Nothing is asked of Whisparr until you open the tab. The tab reads the scene again each time you open
it, and after each action.

## What the tab says

The scene's state is at the top right: **Monitored**, **Unmonitored**, **Not added**, **Excluded**,
**Unknown** or **No usable ID**. When Whisparr has the scene, the tab shows these facts:

| Fact                | What it is                                                                |
| ------------------- | ------------------------------------------------------------------------- |
| **File quality**    | The quality of the file Whisparr has.                                     |
| **Quality profile** | The Whisparr profile that decides which files it accepts.                 |
| **Upgrades until**  | The quality at which Whisparr stops replacing the file with a better one. |

A fact with nothing to show is left out. Without **File quality**, Whisparr has no file for the scene.
A **Quality profile** with no **Upgrades until** does not allow upgrades.

While the scene is in Whisparr's download queue, the tab shows its progress, such as **Downloading**
and **45%** over a bar, or **Queued**. The [Missing tab](./missing#what-each-card-says) lists what
each word means. **Search** is not shown during that time, except after **Download failed** or
**Import failed**.

**Open in Whisparr**, at the bottom, opens the scene's own page in Whisparr in a new tab. The link
uses the **Whisparr web address** from the [settings](./settings#connection).

## When Whisparr does not have your file

When Cove has a file for the scene and Whisparr does not, a box says **Whisparr does not have your
file**. If the scene is monitored, Whisparr downloads it again when your indexers offer it. Link
your file to stop that. If the scene is not monitored, link your file so that Whisparr knows you
have it.

1. In the box, select **Link my file**. The button reads **Linking your file** while the job runs.
2. When the job ends, read its result at the bottom of the tab, for example _1 folder created, 1 file
   linked, 1 imported by Whisparr._
3. Wait for the box to go away. Whisparr imports the file on its own schedule, and the tab checks for
   two minutes. If the box is still there after that, open the tab again later.

Linking downloads nothing. It works as [Link my files](./linking) does for a studio or performer. If
the file cannot be linked, the result says why. See
[A job says some files were not linked](./troubleshooting#a-job-says-some-files-were-not-linked).

To link new files without doing this for each scene, turn on
[Link new files after each Cove scan](./linking#link-new-files-after-each-cove-scan).

## The buttons

The tab shows only the buttons that apply to the scene's state. None asks for confirmation.

| State                                           | Button               | What it does                                                                                  |
| ----------------------------------------------- | -------------------- | --------------------------------------------------------------------------------------------- |
| **Not added**                                   | **Add to Whisparr**  | Adds the scene, unmonitored. Downloads nothing.                                               |
| **Unmonitored**                                 | **Monitor**          | Tells Whisparr to want the scene.                                                             |
| **Monitored**                                   | **Unmonitor**        | Tells Whisparr to stop wanting the scene. Files you already have stay.                        |
| **Unmonitored** or **Monitored**                | **Search**           | Asks Whisparr to look for the scene now and download what it finds.                           |
| **Not added**, **Unmonitored** or **Monitored** | **Exclude**          | Puts the scene on Whisparr's exclusion list, so Whisparr does not add it. Also unmonitors it. |
| **Excluded**                                    | **Remove exclusion** | Takes the scene off that list. Does not monitor it again.                                     |

**Exclude** is at the bottom right of the tab. Whisparr can still download an excluded scene that is
monitored, so **Exclude** also unmonitors the scene. If Whisparr unmonitors the scene but does not
exclude it, the tab says why and shows **Unmonitored**. Select **Exclude** again.

An excluded scene shows only **Remove exclusion**. Select it before you add, monitor or search for the
scene.

### What Monitor and Search can download

**Search** starts a search straight away. **Monitor** starts no search, but Whisparr downloads a
monitored scene when your indexers offer it. A line under the buttons says when they can download the
scene, download it again or get a better file.

Whisparr replaces a file with a better one only when the scene's quality profile allows upgrades, and
only up to the quality in **Upgrades until**. When the profile does not allow upgrades, Whisparr keeps
the file it has, even on a monitored scene. You change this in the profile, in Whisparr.

After **Search**, the tab says _Whisparr is searching for this scene._ This does not mean that
Whisparr found anything. When it does, the tab shows the download the next time you open it. If the
tab says _Whisparr accepted the search, but Cove could not confirm it._, look in Whisparr before you
search again. See [Whisparr accepted a search that Cove could not
confirm](./troubleshooting#whisparr-accepted-a-search-that-cove-could-not-confirm).

### What Add uses

**Add to Whisparr** gives the scene the [Quality profile](./settings#quality-profile) from the
settings, and puts it in the Whisparr root folder that holds its file. If Cove cannot use the
profile or finds no root folder, nothing is added and the tab says why. See [Which root folder an
add uses](./settings#which-root-folder-an-add-uses).

## When the tab shows a box or no buttons

An amber box names a problem and how to fix it, for example **Cove could not reach Whisparr**. Some
have a **Try again** button. While a [setup check](./settings#setup-check) fails, the buttons are
shown but unavailable.

[The scene tab shows a message](./troubleshooting#the-scene-tab-shows-a-message) lists the messages
and what to do.

## What one tab open costs

Up to four small requests to Whisparr: the scene, the exclusion list, the quality profile and the
download queue. None of them starts a search.

## Act on a selection of scenes

Select scenes in Cove's videos list, then select **Whisparr** in the selection bar.

A small panel opens under the button, headed by the Whisparr mark and the word Whisparr. While Cove
checks the setup, it says _Checking the Whisparr Sync setup_ and the rows cannot be selected. If a
[setup check](./settings#setup-check) fails, it shows only the reason and **Close**.

The panel offers six rows in three groups, in one fixed order that never changes: adding and
monitoring first, then the only row that starts a search, then the two rows that change what Whisparr
accepts in future.

| Row                     | What it does                                                                                                       |
| ----------------------- | ------------------------------------------------------------------------------------------------------------------ |
| 1. **Add**              | Adds every selected scene Whisparr does not have yet, unmonitored. Nothing is monitored or downloaded.             |
| 2. **Monitor**          | Tells Whisparr to want every selected scene that is in Whisparr. They can download.                                |
| 3. **Unmonitor**        | Tells Whisparr to stop wanting them. Automatic downloads stop. Nothing is deleted.                                 |
| 4. **Search**           | Asks Whisparr to look for every selected scene it is monitoring, and to download what it finds.                    |
| 5. **Exclude**          | Stops monitoring every selected scene and puts it on Whisparr's exclusion list, so Whisparr does not add it again. |
| 6. **Remove exclusion** | Takes every selected scene back off Whisparr's exclusion list. Whisparr can add them again.                        |

**Row 4 starts a search, and Monitor lets Whisparr download a scene when your indexers offer it.** If
Whisparr does not have your file for a scene, either row can download that scene again. See
[When Whisparr does not have your file](#when-whisparr-does-not-have-your-file).

Press Escape or Tab, or select outside the panel, to close it without sending anything.

**Monitor**, **Search** and **Exclude** ask you to confirm first. The heading names the row and how many
scenes you selected, such as **Exclude 12 scenes**, and the text says what the row does. Select
**Cancel** and nothing is sent.

**Exclude** deletes no file. **Remove exclusion** runs without a confirmation, because it takes the
scenes off the list again. It does not monitor them again.

### What the selection run reports

What you choose runs as one background job. Its progress and its result appear in **Settings →
Operations → Jobs**, under the row you chose and how many scenes you selected, such as **[Whisparr
Sync] Search, 3 scenes**. With **Show Whisparr status** on, each selected card's badge reads
**Working** until the job ends, then shows the scene's new state.

When the job ends, the entry's line counts the selection with the row's own verb, such as _10 scenes
added, 2 already in Whisparr, 1 refused by Whisparr._ A scene Cove passed over counts as _skipped_. A
scene Whisparr gave no clear answer for counts as _not confirmed by Whisparr_. A figure that is zero
is left out. When no scene was changed, the line starts with a sentence such as _Nothing was added._,
or with a zero when Whisparr may have changed one, such as _0 scenes added, 1 not confirmed by
Whisparr._ Search ends with how
many scenes Whisparr is searching for, such as _Whisparr is searching for 3 scenes._ For Add,
"already" is a scene Whisparr already has. For Monitor and Unmonitor, it is a scene already in that
state, such as _2 already monitored_, and nothing is sent for it. For Exclude, it is a scene already
on its exclusion list and not monitored, and nothing is sent for it. An excluded scene that Whisparr
still monitors is unmonitored and counts as _excluded_. For Remove exclusion, it is a scene not on
that list.

A scene Whisparr excluded itself because of its release date counts as _excluded_ when you select
**Exclude**. From then on it is your exclusion, so **Add my scenes** and **Sync library to Whisparr**
leave it out.

After every **Search**, and when any scene failed or was skipped, the Whisparr panel opens again when
the job ends, if you are still
on the same page. It names the row and the selection, such as **Add 12 scenes**, and shows that line.

The entry also counts every scene in the selection by outcome:

- **Succeeded** is a scene the row was applied to, or one that was already in that state: already in
  Whisparr for Add, already monitored for Monitor, already unmonitored for Unmonitor, already on the
  exclusion list for Exclude, or not on it for Remove exclusion.
- **Failed** is a scene Whisparr refused, or one Whisparr did not confirm.
- **Skipped** is a scene passed over for a stated reason: no instance connected, a scene your Cove
  account cannot see, no usable ID, no quality profile Cove can use, no Whisparr root folder for its
  files, a scene Whisparr does not have, a scene it is not monitoring, or a scene on its exclusion
  list (for Add, Monitor and Search).

Nothing is sent to Whisparr for a scene your Cove account cannot see.

The entry reports counts and names no scene.

### The two limits

How many scenes you can act on at once depends on the row.

| Rows             | Limit       |
| ---------------- | ----------- |
| 1, 2, 3, 5 and 6 | 1000 scenes |
| 4, Search        | 100 scenes  |

Search has the lower limit because Whisparr searches every indexer it has for each scene.

The panel states the limit before you select anything. With more than 100 scenes selected,
**Search** is unavailable and says _Select 100 or fewer scenes to search._ The other rows still
work. With more than 1000 selected, the panel says _Too many scenes selected. Select 1,000 or
fewer._ and offers no row. Cove keeps your selection, so you can select fewer and repeat over the
rest.

## Permissions

- **Reading** the tab needs Cove's **Videos** view permission (`videos.read`). Every default
  read-only role holds it.
- **Every button that changes Whisparr**, on the tab and in the selection bar, needs permission to
  configure extensions. No default Viewer or Member role holds it. Without it, the tab shows no
  buttons and says _Your Cove account cannot change Whisparr. It needs permission to configure
  extensions._ The selection bar offers no Whisparr button.
- **Search** needs that same permission, on the tab and in the selection panel. It is the one
  action here that spends your bandwidth and your disk, so it is not reachable by a reader who cannot
  configure the extension.
