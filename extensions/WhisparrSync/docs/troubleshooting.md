---
id: troubleshooting
title: Troubleshooting
sidebar_position: 6.5
description: What each Whisparr Sync message means when something does not work, and what to do about it.
---

## Connection

### Test connection fails

**Connect**, and **Test connection** once a connection is stored, give one of five answers when they
fail. Each one sends you somewhere different.

| The page says                                                                                                                           | What it means                                                                                                            |
| --------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------ |
| Enter the full Whisparr address, starting with http:// or https://…                                                                     | The address has no `http://` or `https://` in front, so nothing was tried.                                               |
| Nothing answered at \<address\>…                                                                                                        | The request left Cove and got no answer. Check the address and port, and that Whisparr is running.                       |
| Whisparr turned that API key down…                                                                                                      | Something answered and refused the key. Check the key, not the address.                                                  |
| \<address\> answered, but not as a Whisparr API…                                                                                        | Something is at that address, but it is not Whisparr's API.                                                              |
| That instance is \<app\> \<version\>, not Whisparr… / That instance is Whisparr \<version\>. Whisparr Sync works only with Whisparr v5… | Whisparr's API answered on a version this extension does not manage, or another \*arr application answered in its place. |

The address is the one Cove reaches Whisparr on, which is not always the one your browser uses. If
Cove runs in a container, that is usually the container name and port rather than `localhost`.

### Whisparr v2 or v3 is refused

Whisparr Sync works with Whisparr v5 only. The test and the **Whisparr connection** check refuse any
other version. Whisparr v5 has no release channel yet, so use a develop build.

### A page says Couldn't reach Whisparr

No answer came from your Whisparr. Make sure it is running. Each surface says this in its own words:

- The Whisparr button on a studio or performer page: _Couldn't reach Whisparr. Check that it is
  running._ Cove asks again by itself for some minutes, and the button returns when Whisparr
  answers.
- The library card badges: _Couldn't reach Whisparr, so no card can show a status._ Press the
  toolbar button again to ask again.
- The Missing tab: _Couldn't read what Whisparr lists for this studio. Try again shortly._ Press
  **Refresh**.
- A scene's **Whisparr** tab shows the reason and **Try again**. Select it to read the scene and the
  setup again.
- The **Whisparr** widget on Cove's dashboard: _Cove can't read Whisparr's queue. Try again
  shortly._ Cove asks again by itself for some minutes.
- The **Whisparr health** section of the settings tab: _Cove can't read Whisparr's health messages.
  Try again shortly._ Reload the page to ask again.

## Setup checks

### A setup check fails

While a check fails, every action that changes Whisparr is unavailable. The setup steps at the top
of the settings tab list each failed check and say what to change. After you change something,
select **Check again**.

| Check                | How to fix a failure                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| -------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr connection  | Under **Connection**, correct the address or the key, then select **Save changes**. [Test connection fails](#test-connection-fails) explains each answer.                                                                                                                                                                                                                                                                                                                                                                                               |
| Metadata source      | Whisparr asks for the source during its first-time setup. Finish that setup in Whisparr.                                                                                                                                                                                                                                                                                                                                                                                                                                                                |
| Cove metadata server | This check only warns, but Cove holds Whisparr's imports until it passes, so no scene arrives without its details. In Cove, go to **Settings → Data Sources & Data → Metadata Servers** and add the server with its API key. Cove takes the held imports in within 15 minutes. Without the server, the Missing tab cannot list scenes either.                                                                                                                                                                                                           |
| Root folder          | When Whisparr has no root folder, add one in Whisparr under **Settings → Media Management**, in **Root Folders**. When a root folder matches no Cove library folder, add the folder that holds it as a library path in Cove, or remove the root folder from Whisparr. If Cove cannot work out the path Whisparr uses, enter it under [Where Whisparr holds your folders](./settings#where-whisparr-holds-your-folders). A library folder Cove has scanned no video in yet gives Cove nothing to compare with: put one video in it and scan the library. |
| File renaming        | In Whisparr, go to **Settings → Media Management**. In **Movie Naming**, turn **Rename Movies** and **Rename Scenes** off, then save. With renaming on, Whisparr moves the files Cove gives it out of the folders Cove made for them.                                                                                                                                                                                                                                                                                                                   |
| Hard links           | In Whisparr, go to **Settings → Media Management**. In **Importing**, turn **Use Hardlinks instead of Copy** on, then save. With it off, Whisparr copies every file in full and your library uses twice the disk.                                                                                                                                                                                                                                                                                                                                       |
| Library write access | See [The library write access check fails](#the-library-write-access-check-fails).                                                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| Import webhook       | In the second setup step, select **Register in Whisparr**.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                              |
| Monitor New Items    | This check only warns. In Whisparr, go to **Settings → General** and turn **Monitor New Items** on, then save. With it off, Whisparr adds the new scenes it finds for a studio or performer you monitor, but does not monitor them, so it does not download them.                                                                                                                                                                                                                                                                                       |

When Cove cannot read a Whisparr setting, the check fails and says so. Cove does not assume a value.
Make sure Whisparr is running, then select **Check again**.

### The library write access check fails

The check names the library folder. Cove either could not write in it, or could not give a file a
second name there.

- **Cove cannot write in the folder.** Give the user that Cove runs as write access to the library
  folder. If Cove runs in Docker, check two things in Cove's container settings. The library mount
  must not end in `:ro`, which makes it read-only. The user the container runs as must own the
  folder, or belong to a group that can write it. Many images set that user with `PUID` and `PGID`.
- **The storage refuses a second name.** Hard links work only on storage that supports them. Drives
  formatted as FAT32 or exFAT do not, and some network shares do not. Move the library folder to
  storage that supports hard links.

### A control or a job says Whisparr Sync is not set up

A control that changes Whisparr reads _Whisparr Sync is not set up. This check failed: \<check\>._
Fix that check, as [A setup check fails](#a-setup-check-fails) describes.

A run that you start, or that starts when you turn monitoring on, checks the setup again when it
begins, because Whisparr's settings can change after you press. If a check fails then, the run sends
nothing to Whisparr, builds no folder and makes no second name. Its line in Cove's job list names
the check, for example: _Nothing was sent to Whisparr. Whisparr Sync is not set up. This check
failed: Hard links. Settings → Extensions → Whisparr Sync shows each check and what to change._

A selection run checks again before it links files. It has already applied the monitoring by then,
so it links nothing and keeps the monitoring it applied. Its line in the job list does not name the
check. See [The job list does not say whether files were linked](#the-job-list-does-not-say-whether-files-were-linked).

If you save a different Whisparr address while an action is starting, the action stops instead of
reaching a Whisparr that was not checked. A run then reads _The Whisparr address changed after its
setup checks passed, so nothing more was sent to Whisparr. Try again._ Start it again.

## Import webhook

### Whisparr refuses the registration

The page says what Whisparr answered, such as _Connection refused (localhost:5073)_, and
names the address an earlier registration still points at. Whisparr tests the address before it
saves it, so it refuses an address it cannot reach itself.

When the callback address points at `localhost` or `127.0.0.1`, the page warns you: a Whisparr in a
container cannot reach Cove there. A Whisparr that runs in Docker reaches Cove at
`host.docker.internal`. Correct the **Callback address** in the **Import webhook** check, then select
**Register in Whisparr** again. If Whisparr already holds the webhook, the address is under **Webhook
details** instead.

### Registering signs you out

The page warns before you register when this can happen: _Registering may sign you out: Whisparr's
check call arrives from another machine, which switches sign-in on._ Cove reads that call as an
instance reachable from outside its own machine. Set a password under **Security & Access** in Cove
first, then register.

### The status line says no import has reached Cove

_Registered, but no import has reached Cove through it yet._ is what a wrong callback address looks
like. Whisparr's **Test** of the connection is not an import and does not count. If Whisparr has
imported something since you registered, open **Webhook details**, check the **Callback address** and
register again.

### The page says the callback secret is travelling in the address

Deliveries carry the callback secret in the address, where proxies and load balancers record it.
Select **Register in Whisparr** to move the secret into a request header. The note clears itself
once a delivery arrives that way.

## Imports

### A download does not appear in Cove

Whisparr calls Cove's import webhook when it finishes an import, and Cove takes the file into your
library. Check these in order:

1. The **Import webhook** check passes. If not, select **Register in Whisparr**.
2. Whisparr has finished. A scene's **Download** row, or the line on a Missing tab card, reads
   **Waiting to import** or **Unable to import automatically** while Whisparr still has work to do.
   Whisparr's own queue says what.
3. The settings tab shows no block headed _Some files Whisparr imported are not in your Cove
   library_. If it does, see [Files that did not reach your library](#files-that-did-not-reach-your-library).

Cove also reads Whisparr's import history every 15 minutes and takes in any import the webhook did
not deliver. The first time Cove reads it, it notes where the history ends and takes in nothing
older.

### Files that did not reach your library

A block marked in red under the setup check lists the files Whisparr imported that Cove did not take in,
headed _Some files Whisparr imported are not in your Cove library_. It appears only when there is
something to list.

The block has one line for each Whisparr root folder with a file that did not arrive. A line with no
folder lists the files no root folder is at fault for. Each line shows the newest three files, and
under each file the reason:

| The page says                                                                                  | What to do                                                                                                                                                                              |
| ---------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| No Cove library folder holds this file.                                                        | Add the folder Whisparr imported into as a Cove library folder, with the same folders below it as Whisparr's root folder.                                                               |
| This name is under more than one of your library folders, so Cove did not choose between them. | Two of your library folders hold a file at this name. Remove the extra copy, or the library folder that sits inside another one.                                                        |
| Cove found this file and would not take it in.                                                 | Cove's own import refused the file. Cove's log names the reason.                                                                                                                        |
| Cove couldn't place this file in your library, so it stayed where Whisparr put it.             | See [A file Cove did not put there](#a-file-cove-did-not-put-there).                                                                                                                    |
| Whisparr reported this file outside all of its root folders.                                   | In Whisparr, go to **Settings → Media Management**, select **Add Root Folder** and add the folder that holds the file.                                                                  |
| Cove could not read any root folder from Whisparr when this file arrived.                      | Fix what the **Root folder** row of the setup check reports, then select **Check again**. Whisparr needs at least one root folder. Then run a library scan in Cove to take the file in. |
| Cove had no library folder to look in when this file arrived.                                  | Add a library folder in Cove's settings, then run a library scan in Cove to take the file in.                                                                                           |
| Cove's import was not available when this file arrived.                                        | The file is already in your library folder. Run a library scan in Cove to take it in.                                                                                                   |
| More than one Cove scene has this scene's ID, so Cove did not choose between them.             | Merge the duplicate scenes in Cove.                                                                                                                                                     |
| Cove could not tell which scene this file belongs to, so it did not take it in.                | Cove matches the file to a scene by its StashDB or ThePornDB ID. Make sure the scene has an ID in Whisparr, and that a Cove scene has the same ID.                                      |

A file leaves the block by itself in two cases:

- Whisparr delivers the file again and Cove takes it in.
- Cove takes in any later file from the same root folder. That clears the root folder's whole line.

A file a library scan takes in stays listed. So do the three reasons about setup - no root folder
from Whisparr, no library folder, and import not available - after you fix the setup, because the
fix takes no file in. Select **Try again** on each file, or take the files in and select
**Dismiss all**. See [Try a file again](./settings#try-a-file-again).

A line shows only its newest three files. When those leave the block, the line still counts the
older files it no longer lists.

A separate line counts the files Cove's regular catch-up could not take in and has moved past. No
later import clears that count.

**Dismiss all** clears every line and the count. It takes nothing in and tries nothing again. Select it
once you have fixed the cause, or have taken the files in yourself.

### A file Cove did not put there

A run's closing line sometimes says: _Some files in the folders Whisparr was given were not put
there by Cove, so they were left alone._ The settings tab reports the same file as _Cove couldn't
place this file in your library, so it stayed where Whisparr put it._

That is a file Whisparr downloaded into one of the `.wsync` folders Cove keeps for it, and Cove
could not place in your library. It is still where Whisparr put it. Cove never removes it, however
long it sits there, and never removes anything else it did not write. Move it into your library
yourself, and Cove's next scan picks it up.

## Linking

### A run says some files were not handed to Whisparr

A run of **Reflect owned**, **Link my file** or a library sync names each kind of file it left out.
So does the job that links new files after a Cove scan. That job also has two lines of its own, which
[Link new files after each Cove scan](./linking#link-new-files-after-each-cove-scan) explains.

| The run says                                                                                                                                            | What to do                                                                                                                                                                                                                                                                                                                                                                                  |
| ------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Some files were not handed to Whisparr: it holds no entry for the scenes they belong to.                                                                | Usually a scene the scope you chose leaves out, such as an older scene under **Monitor new releases**. Cove does not add the scene, so your choice stands.                                                                                                                                                                                                                                  |
| Files whose scene carries no identifier in the metadata source Whisparr uses were not handed to Whisparr.                                               | After a Cove scan, the line covers one or more new files. Identify their scenes in Cove, and Cove links the files by itself. After **Reflect owned**, none of the studio's or performer's files can be named to Whisparr. Give each scene a StashDB or ThePornDB identifier in Cove, whichever one your Whisparr uses, and run **Reflect owned** again.                                     |
| Nothing could be handed to Whisparr: Cove holds these folders under none of its library paths.                                                          | The files are outside every Cove library path. Where the run handed other files over, the line starts _Some folders were not handed to Whisparr_ instead. Add the folder that holds those files as a library path in Cove, and run **Reflect owned** again.                                                                                                                                 |
| Nothing under \<folder\> could be handed to Whisparr: …                                                                                                 | Cove could not match this library folder to a folder in Whisparr. Where the line says _Whisparr's answer … could not be read_, check that Whisparr is running, then run **Reflect owned** again. Otherwise enter the folder's path under [Where Whisparr holds your folders](./settings#where-whisparr-holds-your-folders), or add the folder as a root folder in Whisparr, then run again. |
| Some files were not linked: they are not on the drive Cove keeps their entity's folder on, and nothing was copied.                                      | Whisparr holds one folder per entry, and a folder is on one drive. Cove registers a studio on the drive most of its files are on, and leaves the files on the other drive where they are.                                                                                                                                                                                                   |
| Some files were not handed to Whisparr: it holds their scene under a different root from the files, and nothing was copied.                             | Whisparr copies a file it imports across two root folders, so Cove leaves the file out rather than make a second copy. Check that each Cove library folder is matched to the right Whisparr root folder under [Where Whisparr holds your folders](./settings#where-whisparr-holds-your-folders), then run **Reflect owned** again.                                                          |
| No files were handed to Whisparr: it declared no root folder, so whether an import would copy the data could not be checked.                            | Whisparr gave Cove no root folder, or Cove could not read them. Add a root folder in Whisparr under **Settings → Media Management**, in **Root Folders**, or check that Whisparr is reachable, then run **Reflect owned** again.                                                                                                                                                            |
| Some files were not linked: the filesystem gave Cove no second name for them, and the user Cove runs as has to be able to write a file to be given one. | See the Linux paragraph under this table.                                                                                                                                                                                                                                                                                                                                                   |
| Nothing under \<folder\> was given a folder of its own: Cove could not write inside that library path.                                                  | Give Cove write access to that library folder. See [The library write access check fails](#the-library-write-access-check-fails).                                                                                                                                                                                                                                                           |

**On Linux, Cove also has to be able to write the file it is linking.** The kernel refuses a second
name for a file the linking user neither owns nor may write. Your own library files are Cove's to
write, so this does not touch them. A file Whisparr downloaded belongs to Whisparr's user, which is
the ordinary arrangement when Cove and Whisparr run in separate containers, and Cove can only give
it a second name if the two share a user or a group with write access to it. Sharing the folder is
not enough.

### Linked and recorded by Whisparr differ

Whisparr has not finished reading the studio's or performer's catalogue, so it holds no entry yet
for some of the files Cove linked. A library sync does not wait for that read. See
[What a run tells you](./linking#what-a-run-tells-you), then
[Starting the run that finishes the job](./linking#starting-the-run-that-finishes-the-job).

### Whisparr lists a scene as missing that Cove has

A file you add to Cove is not linked until a run reaches it. Until then, Whisparr lists that scene as
missing, and a monitored missing scene downloads again. Open the scene's **Whisparr** tab and select
**Link my file**. See
[When Whisparr has no file for a scene Cove has](./scenes#when-whisparr-has-no-file-for-a-scene-cove-has).

To link new files by themselves from now on, turn on
[Link new files after each Cove scan](./linking#link-new-files-after-each-cove-scan).

### The Missing tab lists a scene Cove has

The tab judges what you own by the identifier your Cove videos carry from the metadata source your
Whisparr uses. A video with no such identifier, or with one from the other source only, reads as
missing. Match the video to that source in Cove, for example in the **Tagger** view of the Videos
page, then select **Refresh** on the tab.

### The job list does not say whether files were linked

Monitoring a selection also links the files you own for every entity in it. Cove computes the job's
closing line from the per-entity counts alone, so the line about the linking step never reaches it.
An entity Whisparr now monitors counts as succeeded whether or not its files were linked. To see
whether linking happens, run **Reflect owned** on one entity from its own menu, which shows the
result line when the run ends.

## The Whisparr button and the scene tab

### The Whisparr button or one of its items is unavailable

Cove shows one reason, not several. Hover the button to read it.

| What you see                                                                                                                         | What it means                                                                                                                                                         |
| ------------------------------------------------------------------------------------------------------------------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| A sentence naming a setup check that failed.                                                                                         | See [A setup check fails](#a-setup-check-fails).                                                                                                                      |
| No Whisparr instance is connected.                                                                                                   | Connect an instance on the Whisparr Sync settings tab.                                                                                                                |
| Cove has no StashDB link for this studio, and your Whisparr finds studios only by StashDB. Link it to StashDB in Cove first.         | See [Cove has no link, or the wrong one, for an entity](#cove-has-no-link-or-the-wrong-one-for-an-entity).                                                            |
| This studio has more than one StashDB link, naming different studios. Keep the right one and remove the others, on its page in Cove. | Cove holds two links from the source your Whisparr uses naming different entities, so neither can be chosen.                                                          |
| Your account can't see this studio, so Cove left it alone.                                                                           | Your Cove account has no access to this entity, so nothing was sent to Whisparr for it.                                                                               |
| Couldn't reach Whisparr. Check that it is running.                                                                                   | See [A page says Couldn't reach Whisparr](#a-page-says-couldnt-reach-whisparr).                                                                                       |
| Couldn't read this from Whisparr.                                                                                                    | The read failed. The button says so rather than falling back to its unmonitored appearance, because not knowing is a different fact from Whisparr monitoring nothing. |
| Waiting for Whisparr to answer the last thing you asked for.                                                                         | A gesture is still on its way. Every item is disabled until it settles.                                                                                               |

The first six are read when the page opens, so the control is already disabled before you press
anything.

### A press is refused with a sentence beneath the control

These reasons are one attempt not finishing, so the control stays pressable. Fix the cause and press
again. Except where the table says otherwise, nothing was sent, nothing was changed and no
background job started. The same sentences follow **Monitor**, **Unmonitor** and a change of scope,
as well as the three items.

A scene tab states five of these beneath its controls: the quality profile, root folder and folder
reasons on Add, and _Whisparr would not do this_ and _Cove could not carry that out_ on any control.

| What you see                                                                                                                                           | What it means                                                                                                                                                                                                                                      |
| ------------------------------------------------------------------------------------------------------------------------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr has no quality profile. Add one there and try again.                                                                                          | On a press that adds. Cove reads the quality profile before the root folder, so an instance offering neither names the quality profile.                                                                                                            |
| Whisparr has no root folder. Add one there and try again.                                                                                              | On a press that adds.                                                                                                                                                                                                                              |
| Whisparr would not do this. Nothing here was changed.                                                                                                  | Whisparr declined. When Whisparr answers the read the page opens with this way, the sentence appears in the menu when you open it.                                                                                                                 |
| Cove could not carry that out. Nothing here was changed; try again shortly.                                                                            | The request did not reach your Whisparr.                                                                                                                                                                                                           |
| Whisparr no longer holds this. Reload for its current state.                                                                                           | On **Search all monitored** and **Add all missing**. Whisparr holds nothing under the entry it held when the page opened. Reload the page.                                                                                                         |
| Whisparr's answer was too large to read. Reload for its current state.                                                                                 | On any read or press. This extension's own limit, not a fault in your instance. A later press may be answered with less.                                                                                                                           |
| Whisparr took the change but doesn't report it. Reload for its current state.                                                                          | The one case where something did happen. Whisparr accepted the change, and the read straight afterwards does not show it, so what Whisparr now holds is unknown. In a selection run the same entity counts as failed.                              |
| Cove doesn't know where Whisparr keeps this folder. Enter its path under "Where Whisparr holds your folders" in Settings → Extensions → Whisparr Sync. | On a press that adds. The files are in a Cove library folder that is not matched to one of your Whisparr's root folders. Enter the path under [Where Whisparr holds your folders](./settings#where-whisparr-holds-your-folders), then press again. |

### A scene tab control is unavailable

The reason is the second half of the control's name. Hover it, or read it with a screen reader.

| What you read                                                                                                   | When                                                  |
| --------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------- |
| A sentence naming a setup check that failed.                                                                    | On all four, until every setup check passes.          |
| Whisparr already holds this scene.                                                                              | On Add, once your Whisparr holds the scene.           |
| Add this to Whisparr before monitoring it.                                                                      | On Monitor, while your Whisparr has no entry.         |
| Add this to Whisparr before searching for it.                                                                   | On Search now, while your Whisparr has no entry.      |
| This scene is excluded in Whisparr, so Cove will not add, monitor or search for it. Remove the exclusion first. | On Add, Monitor and Search now, on an excluded scene. |
| Couldn't read this from Whisparr.                                                                               | On all four, while the state is unknown.              |
| Waiting for Whisparr to answer the last thing you asked for.                                                    | On all four, while any one press is on its way.       |

After a refused Add, Add stays unavailable with the same reason until you press another control or
open the scene again.

Some reasons cover the whole tab. The tab then shows only the reason, with no state, no facts and
no controls: no Whisparr instance is connected, Cove has no link for the scene from the metadata
source your Whisparr uses, Cove holds more than one link from that source naming different scenes,
or your Whisparr could not be reached or declined the read.

### Search now finds nothing

Cove does not read your Whisparr's indexer list and disables no control for it. With no indexer
configured, a search reaches your Whisparr and finds nothing, and Cove does not explain why.
Whisparr's own screens do.

### Cove has no link, or the wrong one, for an entity

Whisparr identifies against one metadata source, StashDB or ThePornDB, which you choose in
Whisparr. So which link an entity needs depends on the source your Whisparr uses, and a link from
the other source does not count. Studio and performer pages show the entity's link chips, so you can
see there which links Cove holds.

- **No link.** Add a link from the source your Whisparr uses on the entity's page in Cove.
- **Several links naming different entities.** Keep the right one and remove the others.
- **A wrong link.** The Missing tab says _StashDB lists no scenes for this studio. The StashDB link
  on this studio may be wrong._ Check the link on the studio's page in Cove and correct it, then
  press **Refresh**. A parent studio can say the same; see
  [A studio's Missing tab shows nothing](#a-studios-missing-tab-shows-nothing).

If you run your own metadata provider address, Cove reads it from the **Metadata provider
endpoints** option. See [Options with no control in the page](./settings#options-with-no-control-in-the-page).

## The Missing tab

### A studio's Missing tab shows nothing

A studio's tab lists only the scenes Whisparr files under that studio. Whisparr files each scene
under the one studio its metadata names, so a parent studio does not get the scenes of its
sub-studios. Some metadata sources list all of a network's scenes under its sub-studios. The parent
studio's tab then has no scenes and says the source lists no scenes for it.

To see those scenes, open the sub-studio's page in Cove. Cove's **Include sub-studio content**
toggle does not change this tab.

The tab says the same when the studio's id in Cove names the wrong studio at the source. If the
studio is not a parent studio, check its id on its page in Cove and correct it. Then press
**Refresh**.

### The Missing tab shows a message instead of scenes

The tab always says which of these it is in. Only the first five clear on a **Refresh**; the rest
need something changed. The sentences below are as a studio page that uses StashDB shows them. The
tab names the source your Whisparr uses, and a performer page says "this performer".

![The Missing tab showing a message in place of scenes: Whisparr does not have this studio yet.](./img/missing-not-in-whisparr.jpg)

| What you see                                                                                                     | What to do                                                                                                                                   |
| ---------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------- |
| Couldn't reach StashDB to check what's missing. Try again shortly.                                               | Press **Refresh**.                                                                                                                           |
| Couldn't read what Whisparr lists for this studio. Try again shortly.                                            | Press **Refresh**.                                                                                                                           |
| Couldn't read what you've excluded in Whisparr, so this list may include scenes you excluded. Try again shortly. | Press **Refresh**. The cards stay on screen.                                                                                                 |
| Cove couldn't check this just now. These are the last values it read.                                            | Press **Refresh**. The cards stay on screen.                                                                                                 |
| Whisparr is still adding the scenes StashDB lists for this studio. Refresh in a while.                           | Whisparr is reading the studio's catalogue. Wait, then press **Refresh**.                                                                    |
| Whisparr has not read in every scene StashDB lists for this studio, so this tab can't say what you are missing.  | Select **List every scene**. See [A studio or performer Whisparr added by itself](./missing#a-studio-or-performer-whisparr-added-by-itself). |
| No Whisparr instance is connected. Connect one under Settings → Extensions → Whisparr Sync.                      | Connect one. See the [Settings reference](./settings).                                                                                       |
| Set up a StashDB source under Settings → Data Sources & Data → Metadata Servers.                                 | Add the source there.                                                                                                                        |
| No StashDB id for this studio. Identify it in Cove first.                                                        | Give the studio an id from the source your Whisparr uses, on its page in Cove. An exact name match is tried as well.                         |
| Whisparr does not have this studio yet, so it lists no scenes to compare against your library.                   | Select **Add to Whisparr...**. See [Browse what you do not own](./missing).                                                                  |
| Whisparr has no quality profile or library root. Set both in Whisparr first.                                     | Shown after you select a row under **Add to Whisparr...**. Add a quality profile and a root folder in Whisparr, then select the row again.   |
| Whisparr did not add this studio. Nothing was changed; try again shortly.                                        | Shown after you select a row under **Add to Whisparr...**. Check that Whisparr is running, then select the row again.                        |
| Whisparr follows only new releases for this studio, so it excludes the older scenes StashDB lists. …             | See [Older scenes of a studio do not appear](#older-scenes-of-a-studio-do-not-appear).                                                       |
| No titles match that search.                                                                                     | Clear the search.                                                                                                                            |
| No scenes match these filters. Clear them to see the whole catalogue.                                            | Clear the filters.                                                                                                                           |
| StashDB lists no scenes for this studio. The StashDB link on this studio may be wrong.                           | Open a sub-studio, or correct the id. See [A studio's Missing tab shows nothing](#a-studios-missing-tab-shows-nothing).                      |
| You own every scene Whisparr lists for this studio.                                                              | Nothing. Whisparr lists fewer scenes than StashDB counts, and the line under the bar says why.                                               |
| You own every scene StashDB lists for this studio.                                                               | Nothing.                                                                                                                                     |

### A filter you expected is not there

The tab leaves out a dropdown it has no values for. It does not show one greyed out. If no missing
scene names a performer, there is no **Performers** dropdown. If no missing scene carries a tag,
there is no **Tags** dropdown. If every missing scene is monitored, or none is, there is no
**Statuses** dropdown.

## Exclusions

### Older scenes of a studio do not appear

While a studio is at **Monitor new releases**, Whisparr does not add a scene released before the
date. It adds an exclusion for that scene instead, with the reason "studio after date". Those
exclusions stay when you change the scope to **Monitor all scenes**, so the older scenes stay out,
and the studio's Missing tab shows no progress line and never catches up. While the studio is at
**Monitor new releases** and the tab has no scene to list, it says _Whisparr follows only
new releases for this studio, so it excludes the older scenes StashDB lists._

Choosing **Monitor new releases** for a studio Whisparr already lists removes none of the scenes it
holds.

To get the older scenes:

1. On the studio's page, select the Whisparr button.
2. Select **Monitor all scenes**, then select **Monitor all scenes** in the confirmation.
3. In Whisparr, go to **Settings** → **Import Lists** → **Import List Exclusions** and remove the
   studio's scenes.
4. In Whisparr, open the studio and select **Refresh & Scan**. Whisparr then reads the studio's
   catalogue again and adds the older scenes. Without this step it adds them only at its next daily
   refresh.
5. Back on the Missing tab, select **Refresh**.

### The Missing tab count stops short of the source's count

Whisparr never adds a scene on its Import List Exclusions, so its count can stop short of your
metadata source's. The line under the bar then reads, for example, **Whisparr lists 1,204 of about
1,205. Scenes on its Import List Exclusions are not listed.** A scene you excluded is not on the
list at all.

### A scene cannot be added, monitored or searched

The scene is on your Whisparr's exclusion list. Your Whisparr itself would still act on an excluded
scene, so Cove refuses these three for it, on the scene tab and in a selection. Select **Remove
exclusion** on the scene's **Whisparr** tab, or the **Remove exclusion** row in the videos selection
bar for several scenes.

## Monitoring

### Unmonitor did not stop a download

**Unmonitor** stops Whisparr adding and wanting new scenes. It does not retract a scene that is
already wanted: that scene stays monitored, and Whisparr can still download it. To stop the back
catalogue you marked wanted, open the entity's **Missing** tab and select **Unmonitor all**. See
[Mark the whole list at once](./missing#mark-the-whole-list-at-once).

### A selection is refused

One gesture takes at most 1000 studios, performers or scenes, and 100 scenes for the videos
selection's **Search now** row. Select more and Cove refuses the whole gesture, states the limit and
changes nothing. Select fewer and repeat over the rest. A selection that lists every entity of a
kind reaches the limit on a library of any size.
