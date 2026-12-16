---
id: scenes
title: Control one scene, or a selection of scenes
sidebar_position: 6
---

Whisparr Sync adds a **Whisparr** tab to a scene's page in Cove. The tab says what your Whisparr
holds for that one scene and gives you four controls over it. A second surface, a Whisparr button in
the videos selection bar, applies one of six actions to every scene you selected.

Connect an instance first. See the
[Settings reference](./settings.md).

## Where the tab is

In the row of tabs on a scene's own page, beside Cove's own tabs. It is named **Whisparr**.

**Nothing is asked of your Whisparr until you open the tab.** Opening a scene's page sends no
request, and the extension puts nothing anywhere else on that page. The tab reads when you open it,
and it reads again each time you open it.

## What the tab says

The tab leads with a header carrying the Whisparr mark, the word Whisparr, and the scene's state on
the right. The state is one of Monitored, Unmonitored, Not added, Excluded or Unknown. When the tab
cannot read the scene at all, it shows only the reason instead. See
[Why a control is unavailable](#why-a-control-is-unavailable).

When the read did not reach Whisparr or did not finish, the tab shows **Try again** beneath the
reason. Select it to read the scene and the setup again, for example once Whisparr is running again.

Beneath the header the tab states up to four facts, all of them your Whisparr's own. It repeats no
title, performer, studio, date or runtime, because Cove's own page already carries those above the
tab.

| Fact                | What it reads                                                 |
| ------------------- | ------------------------------------------------------------- |
| **Quality**         | The name your Whisparr gives the file it holds for the scene. |
| **Quality profile** | The name of the profile your Whisparr applies to the scene.   |
| **Cutoff**          | The quality that profile stops upgrading at, by name.         |
| **Download**        | Where the scene is in your Whisparr's download queue.         |

**A fact your Whisparr names nothing for is left out.** A scene it holds no file for draws no
Quality row, and a scene it has no entry for at all draws no fact card. The state in the header is
where you read that, on every scene the tab can read.

**A read that did not finish says so on its own**, above the facts, and never in a value's place. So
an absent row is your Whisparr having nothing to name, and never a failed read.

When the scene read succeeds and the profile read does not, the tab keeps the facts it did establish
and says the read did not complete.

The **Download** row uses Whisparr's own queue words, such as **Queued**, **Downloading 45%** or
**Waiting to import**. The [Missing tab](./missing.md#what-each-card-says) lists every one. A
scene that is not in the queue draws no Download row. When the queue read does not finish, the tab
also draws no Download row and says nothing about it, because the other facts are still correct.

When your Whisparr holds the scene, **Open in Whisparr** appears beneath the facts. Select it to
open the scene's own page in Whisparr, in a new tab. The link uses the **Whisparr web address**
from the [settings](./settings.md#connection).

## When Whisparr has no file for a scene Cove has

Whisparr lists a scene as missing when it holds the scene but no file for it. When Cove has a file
for that scene, the tab warns you beneath the facts:

> Whisparr lists this scene as missing, but Cove has its file. Whisparr downloads a missing scene it
> monitors when your indexers offer it. Link my file gives Whisparr the file Cove has.

This happens to a file you add to Cove after the last run that linked its scenes. Cove does not
link a new file on its own.

To link it:

1. Beneath the warning, select **Link my file**.
2. Read the line beneath it. It says _Started. Its progress is in Cove's job list._ while the run
   goes, then the run's own result, such as _1 given a folder of their own, 1 linked, 1 recorded by
   Whisparr, 0 refused._
3. When the run ends, Whisparr imports the file on its own schedule. The tab reads the scene again
   every two seconds for two minutes, and the warning and the button go away once Whisparr has the
   file. The result line stays. If the warning is still there after two minutes, open the tab again
   later.

The run links this one scene the way [Reflect owned](./linking.md) links each scene of a studio or
performer. It never adds the scene to Whisparr and downloads nothing. Cove's job list names it by
the scene's title, such as **[Whisparr Sync] Link my file, Poolside Afternoon**. When the run cannot
link the file, its line says why, in the same words a Reflect owned run uses.

## The four controls

Each control is a full-width bar on its own row, in one fixed order. None asks for confirmation. The
controls sit in a rail beside Cove's own, so each names your Whisparr; the selection popover's rows
name the same verbs more shortly.

| Control                   | What it does                                                                         |
| ------------------------- | ------------------------------------------------------------------------------------ |
| **Add to Whisparr**       | Adds the scene to your Whisparr, unmonitored. Downloads nothing.                     |
| **Monitor in Whisparr**   | Tells your Whisparr to want the scene. Downloads nothing now.                        |
| **Unmonitor in Whisparr** | The same control once the scene is monitored. Nothing already downloaded is removed. |
| **Search now**            | Asks your Whisparr to look for the scene now.                                        |
| **Exclude from Whisparr** | Puts the scene on your Whisparr's exclusion list, so it is not added again.          |
| **Remove exclusion**      | The same control once the scene is excluded. Takes it back off the list.             |

The set is four controls. Monitor and Unmonitor are one control with two labels, and so are
Exclude and Remove exclusion, so the tab never shows both labels of either.

After every press the tab reads the scene again and draws what your Whisparr then holds. What
changes on screen is the state and the facts, not a message.

### What Search now and Monitor download

**Search now is the only control here that starts a search.** Monitor tells your Whisparr to want
the scene, and your Whisparr downloads a wanted scene when your indexers offer it. Add and Exclude
download nothing.

Search now reports that **Whisparr is searching for this scene**, and says that what it downloads
appears in Cove after the import. That is what Cove establishes: it asks your Whisparr for the search, then
reads the command back off your instance under the identifier your instance gave it. It does not
report that anything was downloaded, because nothing about a download has happened yet. Whisparr
decides which indexers it asks, what it accepts and how long it takes. Once it grabs a release, the
**Download** row shows it the next time the tab reads the scene.

Nothing is retried. One press is one request.

Search now works on a scene your Whisparr holds whether or not it monitors it. A search in a
selection is narrower: it covers only the selected scenes your Whisparr monitors.

### There is no separate control for better files

A monitored scene already takes better files up to its cutoff on its own. Search now is how you ask
your Whisparr to look straight away. In Whisparr a search for a better
file and a search for the scene are the same request, and the scene carries no
separate flag for one, so a second control would send the same thing under another name.

### Excluding is undone where you did it

**Exclude from Whisparr** becomes **Remove exclusion** on that same scene's tab. A selection you
excluded by mistake is fixed with the selection's own **Remove exclusion** row. You do not have to
go into Whisparr's own settings for either.

While a scene is excluded, Add, Monitor and Search now are unavailable and say why. Your Whisparr
itself would still act on an excluded scene, so Cove refuses these three for it, on the tab and in a
selection.

**An exclusion Cove creates carries the scene's title from Cove.** In your Whisparr's own exclusion
list the row reads the title the video has in Cove. A video with no title in Cove reads
`Scene <identifier>` there instead.

## Why a control is unavailable

A control that cannot act is disabled and carries its own reason. Hover it, or read it with a screen
reader, and the reason is the second half of the control's name. Cove gives one reason, not several.

| What you read                                                                                                   | When                                                                      |
| --------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------- |
| A sentence naming a setup check that failed.                                                                    | On all four, until every [setup check](./settings.md#setup-check) passes. |
| Whisparr already holds this scene.                                                                              | On Add, once your Whisparr holds the scene.                               |
| Add this to Whisparr before monitoring it.                                                                      | On Monitor, while your Whisparr has no entry.                             |
| Add this to Whisparr before searching for it.                                                                   | On Search now, while your Whisparr has no entry.                          |
| This scene is excluded in Whisparr, so Cove will not add, monitor or search for it. Remove the exclusion first. | On Add, Monitor and Search now, on an excluded scene.                     |
| Couldn't read this from Whisparr.                                                                               | On all four, while the state is unknown.                                  |
| Waiting for Whisparr to answer the last thing you asked for.                                                    | On all four, while any one press is on its way.                           |

A press that fails states its reason beneath the controls. The controls return to pressable, so you
can fix the instance and press again. After a refused Add, Add stays unavailable with the same reason
until you press another control or open the scene again.

| What you read                                                                                                                                          | What it means                                                                                                                |
| ------------------------------------------------------------------------------------------------------------------------------------------------------ | ---------------------------------------------------------------------------------------------------------------------------- |
| Whisparr would not do this. Nothing here was changed.                                                                                                  | Your Whisparr answered and declined.                                                                                         |
| Cove could not carry that out. Nothing here was changed; try again shortly.                                                                            | The request did not reach your Whisparr.                                                                                     |
| Whisparr has no quality profile. Add one there and try again.                                                                                          | On Add. Your Whisparr offers no profile to add the scene under.                                                              |
| Whisparr has no root folder. Add one there and try again.                                                                                              | On Add. Your Whisparr offers no library root.                                                                                |
| Cove doesn't know where Whisparr keeps this folder. Enter its path under "Where Whisparr holds your folders" in Settings → Extensions → Whisparr Sync. | On Add. The scene's file is in a Cove library folder that is not matched to one of your Whisparr's root folders in settings. |

Some reasons cover the whole tab rather than one control. The tab then shows only the reason, with
no header, no state, no facts and no controls: no Whisparr instance is connected, Cove has no link
for the scene from the metadata source your Whisparr uses, Cove holds more than one link from that
source naming different scenes, or your Whisparr could not be reached or declined the read. Both
link reasons name the source, StashDB or ThePornDB, so you know which link to look at. They are
stated apart because they ask different things of you: the first needs a link added, the second
needs the links that do not belong on the scene's page in Cove removed.

**Nothing is said about your Whisparr's indexers.** Cove does not read your indexer list and disables
no control for it. With no indexer configured, a search reaches your Whisparr and finds nothing, and
Cove does not explain why. Your Whisparr's own screens do.

## What one tab open costs

**Four requests to your Whisparr, each time you open the tab.** One for the scene, one that asks
whether the scene is on your Whisparr's exclusion list, one for the quality profile the scene
names, and one that reads your Whisparr's queue for that scene alone. A scene your Whisparr has no
entry for skips the queue read. Nothing is cached, so the
facts are always the ones your instance holds now and leaving the tab and coming back asks again.

The cutoff is the reason for the profile request: your Whisparr states the cutoff on the profile
rather than on the scene, and as a number that has to be resolved against that profile's own
qualities to become a name.

## Act on a selection of scenes

Select scenes in Cove's videos list, then press **Whisparr** in the selection bar. Its rows are
unavailable until every [setup check](./settings.md#setup-check) passes.

A small popover opens, headed by the Whisparr mark, the product's name and how many scenes you
selected. It offers six rows, each drawing a glyph and its own name, in one fixed order that never
changes: safest first, the only row that can download fourth, and the two rows that change what your
Whisparr accepts in future last.

A row names its verb alone. The popover is already headed with the product's name, so these rows are
shorter than the tab controls above that carry the same verbs.

| Row                     | What it does                                                                               |
| ----------------------- | ------------------------------------------------------------------------------------------ |
| 1. **Add**              | Adds every selected scene your Whisparr does not hold yet, unmonitored. Downloads nothing. |
| 2. **Monitor**          | Tells your Whisparr to want every selected scene. Downloads nothing now.                   |
| 3. **Unmonitor**        | Tells your Whisparr to stop wanting them. Nothing already downloaded is removed.           |
| 4. **Search now**       | Asks your Whisparr to look for every selected scene it is monitoring.                      |
| 5. **Exclude**          | Puts every selected scene on your Whisparr's exclusion list.                               |
| 6. **Remove exclusion** | Takes every selected scene back off your Whisparr's exclusion list.                        |

**Row 4 is the only row that can download files.** Closing the overlay without choosing a row sends
nothing.

**Search now** and **Exclude** ask you to confirm first. The confirmation names how many scenes you
selected and says what the row does. Cancelling sends nothing.

**Remove exclusion** runs without a confirmation, because it undoes **Exclude**.

### What the selection run reports

What you choose runs as one background job. Its progress and its result appear in Cove's own job
list. With **Show Whisparr status** on, each selected card's badge reads **Working** until the job
ends, then shows the scene's new state. The job list names the row
you chose and how many scenes you selected, such as **[Whisparr Sync] Search now, 3 scenes**.

When the run ends, the entry's line counts the selection, such as _1 applied, 1 already so, 0
refused._ Three cases count as already so. For Add, it is a scene your Whisparr already holds. For
Exclude, it is a scene already on its exclusion list, and nothing is sent for it. For Remove
exclusion, it is a scene not on that list.

The entry also counts every scene in the selection by outcome:

- **Succeeded** is a scene the verb was applied to.
- **Failed** is a scene your Whisparr declined, or one the request did not reach it for.
- **Skipped** is a scene passed over for a stated reason: no instance connected, a scene your Cove
  account cannot see, no usable link, your Whisparr offering no quality profile or no library root, a
  scene it already holds, a scene it has no entry for, a scene it is not monitoring, a scene on its
  exclusion list (for Add, Monitor, Search now and Exclude), or a scene not on that list (for
  Remove exclusion).

Nothing is sent to Whisparr for a scene your Cove account cannot see.

A scene selected twice is acted on once. The entry names no scene: it reports counts, so nothing it
holds grows with the size of your selection.

### The two limits

One gesture is bounded, and which limit applies depends on the row.

| Rows             | Limit       |
| ---------------- | ----------- |
| 1, 2, 3, 5 and 6 | 1000 scenes |
| 4, Search now    | 100 scenes  |

Search now has the lower limit because its cost multiplies outside Cove: one press becomes one search
per scene against every indexer your Whisparr has.

**A selection over a limit sends nothing at all.** Cove refuses the whole gesture, states the limit
that applied in the same overlay, and keeps your selection, so you can select fewer and repeat over
the rest. No part of the selection is acted on.

## Permissions

- **Reading** the tab needs Cove's **Videos** view permission (`videos.read`). Every default
  read-only role holds it.
- **Every control on the tab**, and the selection bar's Whisparr button, needs permission to
  configure extensions. No default Viewer or Member role holds it.
- **Search now** needs that same permission, on the tab and in the selection overlay. It is the one
  action here that spends your bandwidth and your disk, so it is not reachable by a reader who cannot
  configure the extension.
