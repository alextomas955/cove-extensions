---
id: scenes
title: Control one scene, or a selection of scenes
sidebar_position: 6
---

Whisparr Sync adds a **Whisparr** tab to a scene's page in Cove. The tab says what Whisparr has for
that one scene and gives you four controls over it. A second surface, a Whisparr button in
the videos selection bar, applies one of six actions to every scene you selected.

Connect an instance first. See the
[Settings reference](./settings).

## Where the tab is

In the row of tabs on a scene's own page, beside Cove's own tabs. It is named **Whisparr**.

**Nothing is asked of Whisparr until you open the tab.** Opening a scene's page sends no
request, and the extension puts nothing anywhere else on that page. The tab reads when you open it,
and it reads again each time you open it.

## What the tab says

The tab leads with a header carrying the Whisparr mark, the word Whisparr, and the scene's state on
the right. The state is one of Monitored, Unmonitored, Not added, Excluded or Unknown. When the tab
cannot read the scene at all, it keeps the header and shows the reason under it. See
[Why a control is unavailable](#why-a-control-is-unavailable).

When the read did not reach Whisparr or did not finish, the tab shows **Try again** under the
reason. Select it to read the scene and the setup again, for example once Whisparr is running again.
When your Cove account lacks the Videos view permission, the tab says _Your Cove account cannot read
Whisparr status. It needs the Videos view permission._ and offers no **Try again**, because reading
again needs the same permission. See [Permissions](#permissions).

Under the header the tab states up to five facts, all of them Whisparr's own. It repeats no title,
performer, studio, date or runtime, because Cove's own page already carries those above the tab.

| Fact                | What it reads                                                               |
| ------------------- | --------------------------------------------------------------------------- |
| **File**            | **In Whisparr** or **Not in Whisparr**: whether Whisparr has a file for it. |
| **Quality**         | The name Whisparr gives the file it has for the scene.                      |
| **Quality profile** | The name of the profile Whisparr applies to the scene.                      |
| **Cutoff**          | The quality that profile stops upgrading at, by name.                       |
| **Queue**           | Where the scene is in Whisparr's download queue.                            |

**A fact Whisparr names nothing for is left out.** A scene Whisparr has no file for draws no
Quality row, and a scene Whisparr does not have draws no facts. The state in the header is where you
read that, on every scene the tab can read.

**A read that did not finish says so on its own**, above the facts, and never in a value's place. So
an absent row is Whisparr having nothing to name, and never a failed read.

When the scene read succeeds and the profile read does not, the tab keeps the facts it did establish
and says the read did not complete.

The **Queue** row uses Whisparr's own queue words, such as **Queued**, **Downloading 45%** or
**Waiting to import**. The [Missing tab](./missing#what-each-card-says) lists every one. A scene
that is not in the queue draws no Queue row. When the queue read does not finish, the tab also draws
no Queue row and says nothing about it, because the other facts are still correct.

When Whisparr has the scene, **Open in Whisparr** appears under the facts. Select it to
open the scene's own page in Whisparr, in a new tab. The link uses the **Whisparr web address**
from the [settings](./settings#connection).

## When Whisparr has no file for a scene Cove has

Whisparr shows a scene as missing when it has the scene but no file for it. When Cove has a file
for that scene, the **File** row reads **Not in Whisparr** and the tab warns you under the facts. On a
monitored scene the warning reads:

> Whisparr has no file for this scene, but Cove has one. Whisparr downloads the scene when your
> indexers offer it. Select Link my file to stop this.

On an unmonitored scene it reads:

> Whisparr has no file for this scene, but Cove has one. Select Link my file to give Whisparr the
> file.

When **Link my file** is unavailable, the warning leaves out the sentence that names it. The
control gives the reason, for example that your Cove account cannot change Whisparr.

This happens to a file you add to Cove after the last run that linked its scenes. To link new files
by themselves from now on, turn on
[Link new files after each Cove scan](./linking#link-new-files-after-each-cove-scan).

To link it:

1. Under the warning, select **Link my file**.
2. Read the line under the controls. It says _The job started. Its progress is in Settings →
   Operations → Jobs._ while the job runs, then _The job finished. The result is in Settings →
   Operations → Jobs._ The result there reads, for
   example, _1 folder created, 1 file linked, 1 imported by Whisparr._
3. When the job ends, Whisparr imports the file on its own schedule. The tab reads the scene again
   every two seconds for two minutes, and the warning and the button go away once Whisparr has the
   file. The result line stays. If the warning is still there after two minutes, open the tab again
   later.

The job links this one scene the way [Link my files](./linking) links each scene of a studio or
performer. It never adds the scene to Whisparr and downloads nothing. **Settings → Operations → Jobs** names it
by the scene's title, such as **[Whisparr Sync] Link my file, Poolside Afternoon**. When the job
cannot link the file, its result says why, in the same words a **Link my files** job uses.

## The four controls

Each control is a full-width button on its own row, in one fixed order. None asks for
confirmation. The controls have the same labels as the rows of the selection panel.

| Control              | What it does                                                                         |
| -------------------- | ------------------------------------------------------------------------------------ |
| **Add**              | Adds the scene to Whisparr, unmonitored. Downloads nothing.                          |
| **Monitor**          | Tells Whisparr to want the scene. Downloads nothing now.                             |
| **Unmonitor**        | The same control once the scene is monitored. Nothing already downloaded is removed. |
| **Search**           | Asks Whisparr to look for the scene now.                                             |
| **Exclude**          | Puts the scene on Whisparr's exclusion list, so it is not added again.               |
| **Remove exclusion** | The same control once the scene is excluded. Takes it back off the list.             |

The set is four controls. Monitor and Unmonitor are one control with two labels, and so are
Exclude and Remove exclusion, so the tab never shows both labels of either. **Add** stays on the
tab once Whisparr has the scene, unavailable, with the reason _This scene is already in Whisparr._

After every action the tab reads the scene again and draws what Whisparr then has. What
changes on screen is the state and the facts, not a message.

### What Search and Monitor download

**Search is the only control here that starts a search.** Monitor tells Whisparr to want the
scene, and Whisparr downloads a wanted scene when your indexers offer it. Add and Exclude download
nothing.

Search reports that **Whisparr is searching for this scene**, and says that what it downloads
appears in Cove after the import. That is what Cove establishes: it asks Whisparr for the search,
then reads the command back from Whisparr under the identifier Whisparr gave it. It does not
report that anything was downloaded, because nothing about a download has happened yet. Whisparr
decides which indexers it asks, what it accepts and how long it takes. Once it grabs a release, the
**Queue** row shows it the next time the tab reads the scene.

Nothing is retried. Each time you select it, Cove sends one request.

Search works on a scene Whisparr has whether or not it monitors it. A search in a selection is
narrower: it covers only the selected scenes Whisparr monitors.

### There is no separate control for better files

A monitored scene already takes better files up to its cutoff on its own. Search is how you ask
Whisparr to look straight away. In Whisparr a search for a better
file and a search for the scene are the same request, and the scene carries no
separate flag for one, so a second control would send the same thing under another name.

### Excluding is undone where you did it

**Exclude** becomes **Remove exclusion** on that same scene's tab. A selection you
excluded by mistake is fixed with the selection's own **Remove exclusion** row. You do not have to
go into Whisparr's own settings for either.

While a scene is excluded, Add, Monitor and Search are unavailable. The tab says once, above them,
_This scene is excluded in Whisparr. Select Remove exclusion to add, monitor or search it._ Whisparr
itself would still act on an excluded scene, so Cove refuses these three for it, on the tab and in a
selection.

**An exclusion Cove creates carries the scene's title from Cove.** In Whisparr's own exclusion list
the row reads the title the video has in Cove. A video with no title in Cove reads
`Scene <identifier>` there instead.

## Why a control is unavailable

A control that cannot act is unavailable and carries its own reason. Hover over it, or read it with
a screen reader, and the reason is the second half of the control's name. A reason that stops two or
more controls is shown once, above them. An action that fails states its reason under the controls,
and the controls become available again. Some reasons cover the whole tab, which then shows only the
header and the reason. Both ID reasons name the source, StashDB or ThePornDB, so you
know which ID to look at.

[A scene tab control is unavailable](./troubleshooting#a-scene-tab-control-is-unavailable) lists
every reason and what to do.

## What one tab open costs

**Four requests to Whisparr, each time you open the tab.** One for the scene, one that asks whether
the scene is on Whisparr's exclusion list, one for the quality profile the scene names, and one that
reads Whisparr's queue for that scene alone. A scene Whisparr does not have skips the queue read.
Nothing is cached, so the facts are always the ones Whisparr has now and leaving the tab and coming
back asks again.

The cutoff is the reason for the profile request: Whisparr states the cutoff on the profile
rather than on the scene, and as a number that has to be resolved against that profile's own
qualities to become a name.

## Act on a selection of scenes

Select scenes in Cove's videos list, then select **Whisparr** in the selection bar. Until every
[setup check](./settings#setup-check) passes, the panel shows only the reason and **Close**.

A small panel opens under the button, headed by the Whisparr mark and the word Whisparr. It offers
six rows in three groups, in one fixed order that never changes: adding and monitoring first, then
the only row that can download, then the two rows that change what Whisparr accepts in future.

| Row                     | What it does                                                                                           |
| ----------------------- | ------------------------------------------------------------------------------------------------------ |
| 1. **Add**              | Adds every selected scene Whisparr does not have yet, unmonitored. Nothing is monitored or downloaded. |
| 2. **Monitor**          | Tells Whisparr to want every selected scene. Only scenes that are in Whisparr are monitored.           |
| 3. **Unmonitor**        | Tells Whisparr to stop wanting them. Nothing already downloaded is removed.                            |
| 4. **Search**           | Asks Whisparr to look for every selected scene it is monitoring.                                       |
| 5. **Exclude**          | Puts every selected scene on Whisparr's exclusion list.                                                |
| 6. **Remove exclusion** | Takes every selected scene back off Whisparr's exclusion list.                                         |

**Row 4 starts a search, and Monitor lets Whisparr download a scene when your indexers offer it.**
Press Escape or Tab, or select outside the panel, to close it without sending anything.

**Monitor**, **Search** and **Exclude** ask you to confirm first. The confirmation names how many
scenes you selected and says what the row does. Select **Cancel** and nothing is sent.

**Remove exclusion** runs without a confirmation, because it undoes **Exclude**.

### What the selection run reports

What you choose runs as one background job. Its progress and its result appear in **Settings → Operations →
Jobs**. With **Show Whisparr status** on, each selected card's badge reads **Working** until the job
ends, then shows the scene's new state. **Settings → Operations → Jobs** names the row you chose and how many
scenes you selected, such as **[Whisparr Sync] Search, 3 scenes**.

When the job ends, the entry's line counts the selection with the row's own verb, such as _10 scenes
added, 2 already in Whisparr, 1 skipped, 1 failed._ A zero after the first figure is left out. For
Add, "already" is a scene Whisparr already has. For Exclude, it is a scene already on its exclusion
list, and nothing is sent for it. For Remove exclusion, it is a scene not on that list.

A scene Whisparr excluded itself because of its release date counts as _excluded_ when you select
**Exclude**. From then on it is your exclusion, so **Add my scenes** and **Sync library to Whisparr**
leave it out.

When any scene failed or was skipped, the Whisparr panel opens again with that line when the job
ends, if you are still on the same page.

The entry also counts every scene in the selection by outcome:

- **Succeeded** is a scene the verb was applied to.
- **Failed** is a scene Whisparr refused, or one the request did not reach it for.
- **Skipped** is a scene passed over for a stated reason: no instance connected, a scene your Cove
  account cannot see, no usable ID, Whisparr offering no quality profile or no root folder, a scene
  it already has, a scene it does not have, a scene it is not monitoring, a scene on its exclusion
  list (for Add, Monitor, Search and Exclude), or a scene not on that list (for Remove exclusion).

Nothing is sent to Whisparr for a scene your Cove account cannot see.

A scene selected twice is acted on once. The entry names no scene: it reports counts, so nothing it
holds grows with the size of your selection.

### The two limits

One gesture is bounded, and which limit applies depends on the row.

| Rows             | Limit       |
| ---------------- | ----------- |
| 1, 2, 3, 5 and 6 | 1000 scenes |
| 4, Search        | 100 scenes  |

Search has the lower limit because its cost multiplies outside Cove: one request becomes one search
per scene against every indexer Whisparr has.

**A selection over a limit sends nothing at all.** Cove refuses the whole gesture, states the limit
that applied in the same panel, and keeps your selection, so you can select fewer and repeat over
the rest. No part of the selection is acted on.

## Permissions

- **Reading** the tab needs Cove's **Videos** view permission (`videos.read`). Every default
  read-only role holds it.
- **Every control on the tab**, and the selection bar's Whisparr button, needs permission to
  configure extensions. No default Viewer or Member role holds it. Without it, every control on the
  tab is unavailable and the tab says _Your Cove account cannot change Whisparr. It needs permission
  to configure extensions._ The selection bar offers no Whisparr button.
- **Search** needs that same permission, on the tab and in the selection panel. It is the one
  action here that spends your bandwidth and your disk, so it is not reachable by a reader who cannot
  configure the extension.
