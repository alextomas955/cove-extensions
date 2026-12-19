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

| The page says                                                                                                                                 | What it means                                                                                                            |
| --------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------ |
| Enter the full Whisparr address, starting with http:// or https://…                                                                           | The address has no `http://` or `https://` in front, so nothing was tried.                                               |
| Nothing answered at \<address\>…                                                                                                              | The request left Cove and got no answer. Check the address and port, and that Whisparr is running.                       |
| Whisparr rejected the API key…                                                                                                                | Something answered and refused the key. Check the key, not the address.                                                  |
| \<address\> is not the Whisparr API…                                                                                                          | Something is at that address, but it is not Whisparr's API.                                                              |
| That address is \<app\> \<version\>. Enter your Whisparr v5 address. / That address is Whisparr \<version\>. Whisparr Sync needs Whisparr v5. | Whisparr's API answered on a version this extension does not manage, or another \*arr application answered in its place. |

The address is the one Cove reaches Whisparr on, which is not always the one your browser uses. If
Cove runs in a container, that is usually the container name and port rather than `localhost`.

### Whisparr v2 or v3 is refused

Whisparr Sync works with Whisparr v5 only. The test and the **Whisparr connection** check refuse any
other version. Whisparr v5 has no release channel yet, so use a develop build.

### A page says Cove could not reach Whisparr

No answer came from your Whisparr. Check that it is running. Each surface says this in its own
words:

- The Whisparr button on a studio or performer page: _Cove could not reach Whisparr. Check that it
  is running._ Cove asks again by itself for some minutes, and the button returns when Whisparr
  answers.
- The library card badges: _Cove could not reach Whisparr. Check that it is running._ Press the
  toolbar button again to ask again.
- The Missing tab: _Cove could not read what Whisparr lists for this studio. Try again shortly._
  Press **Refresh**.
- A scene's **Whisparr** tab: _Cove could not reach Whisparr to read this scene. Check that it is
  running._ Select **Try again** to read the scene and the setup again.
- The **Whisparr** widget on Cove's dashboard: _Cove could not read Whisparr's queue._ Cove asks
  again by itself for some minutes.
- The **Whisparr health** block in the setup section of the settings tab: _Cove could not read
  Whisparr's health messages. Try again shortly._ Reload the page to ask again.

## Setup checks

### A setup check fails

While a check fails, every action that changes Whisparr is unavailable. The setup steps at the top
of the settings tab list each failed check and say what to change. After you change something,
select **Check again**.

| Check                | How to fix a failure                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                              |
| -------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr connection  | In the first setup step, correct the address or the key, then select **Save changes**. [Test connection fails](#test-connection-fails) explains each answer.                                                                                                                                                                                                                                                                                                                                                                      |
| Metadata source      | Whisparr asks for the source during its first-time setup. Finish that setup in Whisparr.                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| Cove metadata server | This check only warns, but Cove holds Whisparr's imports until it passes, so no scene arrives without its details. In Cove, go to **Settings → Data Sources & Data → Metadata Servers** and add the server with its API key. Cove imports the held files within 15 minutes. Without the server, the Missing tab cannot list scenes either.                                                                                                                                                                                        |
| Root folder          | When Whisparr has no root folder, add one in Whisparr's **Settings → Media Management**, in **Root Folders**. When a root folder matches no Cove library folder, add the folder that holds it as a library path in Cove, or remove the root folder from Whisparr. If Cove cannot work out the path Whisparr uses, enter it under [Folder paths in Whisparr](./settings#folder-paths-in-whisparr). A library folder Cove has scanned no video in yet gives Cove nothing to compare with: put one video in it and scan the library. |
| File renaming        | In Whisparr, go to **Settings → Media Management**. In **Movie Naming**, turn **Rename Movies** and **Rename Scenes** off, then save. With renaming on, Whisparr moves the files Cove gives it out of the folders Cove made for them.                                                                                                                                                                                                                                                                                             |
| Hard links           | In Whisparr, go to **Settings → Media Management**. In **Importing**, turn **Use Hardlinks instead of Copy** on, then save. With it off, Whisparr copies every file in full and your library uses twice the disk.                                                                                                                                                                                                                                                                                                                 |
| Library write access | See [The library write access check fails](#the-library-write-access-check-fails).                                                                                                                                                                                                                                                                                                                                                                                                                                                |
| Import webhook       | In the second setup step, select **Register in Whisparr**.                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| Monitor New Items    | This check only warns. In Whisparr, go to **Settings → General** and turn **Monitor New Items** on, then save. With it off, Whisparr adds the new scenes it finds for a studio or performer you monitor, but does not monitor them, so it does not download them.                                                                                                                                                                                                                                                                 |

When Cove cannot read a Whisparr setting, the check fails and says so. Cove does not assume a value.
Check that Whisparr is running, then select **Check again**.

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

### A control or a job says Whisparr Sync setup is not finished

A control that changes Whisparr reads _Whisparr Sync setup is not finished. The \<check\> check
failed. Fix it in Settings → Extensions → Whisparr Sync._ While the connection check fails, it reads
_Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync._ instead. Fix that
check, as [A setup check fails](#a-setup-check-fails) describes.

A job that you start, or that starts when you turn monitoring on, checks the setup again when it
begins, because Whisparr's settings can change after you press. If a check fails then, the job sends
nothing to Whisparr, builds no folder and makes no link. Its result in **Settings → Operations → Jobs** names the
check, for example: _Nothing was sent to Whisparr. Whisparr Sync setup is not finished. The Hard links
check failed. Finish it in Settings → Extensions → Whisparr Sync._

A selection job checks again before it links files. It has already applied the monitoring by then,
so it links nothing and keeps the monitoring it applied. Its result does not name the check. See
[A job result does not say whether files were linked](#a-job-result-does-not-say-whether-files-were-linked).

If you save a different Whisparr address while an action is starting, the action stops instead of
reaching a Whisparr that was not checked. A job then reads _The Whisparr address changed after its
setup checks passed, so nothing more was sent to Whisparr. Try again._ Start it again.

## Import webhook

### Whisparr refuses the registration

The page says _Whisparr did not add the webhook. Check the webhook URL. Whisparr said:_ followed by
Whisparr's answer, such as _Connection refused (localhost:5073)_. Whisparr tests the URL before it
saves it, so it refuses a URL it cannot reach itself.

When the webhook URL points at `localhost` or `127.0.0.1`, the page warns you: a Whisparr in a
container cannot reach Cove there. A Whisparr that runs in Docker reaches Cove at
`host.docker.internal`. In the second setup step, the **Webhook URL** field is under **Use another
URL, or add the webhook by hand**, which opens by itself after a refusal. Correct the URL, then
select **Register in Whisparr** again. If Whisparr already has the webhook, the field is in the
**Import webhook** row under **Options** instead, with **Register again**.

### Registering signs you out

The page warns before you register when this can happen: _Set a password in Settings → Security & Access
first. Registering can turn on Cove's sign-in and sign you out._ Whisparr's check call can arrive
from another machine, and Cove reads that call as an instance reachable from outside its own
machine. Set a password in Cove's **Settings → Security & Access**
first, then register.

### The status line says no import has reached Cove

_Import webhook registered. No import yet._ is what a wrong webhook URL looks like. Whisparr's
**Test** of the connection is not an import and does not count. If Whisparr has imported something
since you registered, open **Import webhook** under **Options**, check the **Webhook URL** and
select **Register again**.

### The page says the webhook secret travels in the URL

The note reads _The webhook secret travels in the URL, where proxies can log it._ Deliveries carry
the webhook secret in the URL, where proxies and load balancers record it. Under **Options →
Import webhook**, select **Register again** to move the secret into a request header. The note
clears itself once a delivery arrives that way.

## Imports

### A download does not appear in Cove

Whisparr calls Cove's import webhook when it finishes an import, and Cove imports the file into
your library. Check these in order:

1. The **Import webhook** check passes. If not, select **Register in Whisparr**.
2. Whisparr has finished. A scene's **Download** row, or the line on a Missing tab card, reads
   **Waiting to import** or **Unable to import automatically** while Whisparr still has work to do.
   Whisparr's own queue says what.
3. The settings tab shows no block headed _Some files Whisparr imported are not in your Cove
   library_. If it does, see [Files that did not reach your library](#files-that-did-not-reach-your-library).

Cove also reads Whisparr's import history every 15 minutes and imports any file the webhook did
not deliver. The first time Cove reads it, it notes where the history ends and imports nothing
older.

### Files that did not reach your library

A block marked in red under the setup check lists the files Whisparr imported that Cove did not import,
headed _Some files Whisparr imported are not in your Cove library_. It appears only when there is
something to list.

The block has one line for each Whisparr root folder with a file that did not arrive. A line with no
folder lists the files no root folder is at fault for. Each line shows the newest three files, and
under each file the reason:

| The page says                                                                                             | What to do                                                                                                                                                                             |
| --------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| No Cove library folder contains this file. Add its folder in Cove's Settings → Library → Paths & Storage. | Add the folder Whisparr imported into as a Cove library folder, with the same folders below it as Whisparr's root folder.                                                              |
| This name is under more than one of your library folders, so Cove did not choose between them.            | Two of your library folders hold a file at this name. Remove the extra copy, or the library folder that sits inside another one.                                                       |
| Cove's import refused this file.                                                                          | Cove's log names the reason.                                                                                                                                                           |
| Cove could not place this file in your library, so it stayed where Whisparr put it.                       | See [A file Cove did not put there](#a-file-cove-did-not-put-there).                                                                                                                   |
| Whisparr imported this file outside its root folders. Add its folder as a root folder in Whisparr.        | In Whisparr, go to **Settings → Media Management**, select **Add Root Folder** and add the folder that holds the file.                                                                 |
| Cove could not read any root folder from Whisparr when this file arrived.                                 | Fix what the **Root folder** row of the setup check reports, then select **Check again**. Whisparr needs at least one root folder. Then run a library scan in Cove to import the file. |
| Cove had no library folder to look in when this file arrived.                                             | Add a library folder in Cove's settings, then run a library scan in Cove to import the file.                                                                                           |
| Cove's import was not available when this file arrived.                                                   | The file is already in your library folder. Run a library scan in Cove to import it.                                                                                                   |
| More than one Cove video has this scene's ID. Merge the duplicates in Cove.                               | Merge the duplicate videos in Cove.                                                                                                                                                    |
| Cove could not tell which scene this file belongs to, so it did not import it.                            | Cove matches the file to a scene by its StashDB or ThePornDB ID. Check that the scene has an ID in Whisparr, and that a Cove video has the same ID.                                    |

A file leaves the block by itself in two cases:

- Whisparr delivers the file again and Cove imports it.
- Cove imports any later file from the same root folder. That clears the root folder's whole line.

A file a library scan imports stays listed. So do the three reasons about setup - no root folder
from Whisparr, no library folder, and import not available - after you fix the setup, because the
fix imports no file. Select **Try again** on each file, or import the files yourself and select
**Dismiss all**. See [Try a file again](./settings#try-a-file-again).

A line shows only its newest three files. When those leave the block, the line still counts the
older files it no longer lists.

A separate line counts the files Cove's regular catch-up could not import and has moved past, such
as _Cove could not import 2 files Whisparr reported and will not try them again. Last one: 3 hours
ago._ No later import clears that count.

**Dismiss all** asks you to confirm, then clears every line and the count. It imports nothing and
tries nothing again. Select it once you have fixed the cause, or have imported the files yourself.

### A file Cove did not put there

A run's closing line sometimes says: _Some files in the folders Whisparr was given were not put
there by Cove, so they were left alone._ The settings tab reports the same file as _Cove could not
place this file in your library, so it stayed where Whisparr put it._

That is a file Whisparr downloaded into one of the `.wsync` folders Cove keeps for it, and Cove
could not place in your library. It is still where Whisparr put it. Cove never removes it, however
long it sits there, and never removes anything else it did not write. Move it into your library
yourself, and Cove's next scan picks it up.

## Linking

### A job says some files were not linked

The job that **Link my files**, **Link my file** or a library sync starts names each kind of file it left out.
So does the job that links new files after a Cove scan. That job also has two lines of its own, which
[Link new files after each Cove scan](./linking#link-new-files-after-each-cove-scan) explains.

| The job says                                                                                                                      | What to do                                                                                                                                                                                                                                                                                                                                                                |
| --------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Some files were not linked: Whisparr has no entry for their scenes.                                                               | Usually a scene the scope you chose leaves out, such as an older scene under **Monitor new releases**. Cove does not add the scene, so your choice stands.                                                                                                                                                                                                                |
| Some files were not linked: their video has no ID from the metadata source your Whisparr uses.                                    | After a Cove scan, the line covers one or more new files. Identify their videos in Cove, and Cove links the files by itself. After **Link my files**, give each video a StashDB or ThePornDB ID in Cove, whichever one your Whisparr uses, and run **Link my files** again.                                                                                               |
| Nothing was linked: These folders are in none of Cove's library folders.                                                          | The files are outside every Cove library path. Where the job linked other files, the line starts _Some folders were not linked_ instead. Add the folder that holds those files as a library path in Cove, and run **Link my files** again.                                                                                                                                |
| Nothing under \<folder\> was linked: …                                                                                            | Cove could not match this library folder to a folder in Whisparr. Where the line says _Whisparr's answer … could not be read_, check that Whisparr is running, then run **Link my files** again. Otherwise enter the folder's path under [Folder paths in Whisparr](./settings#folder-paths-in-whisparr), or add the folder as a root folder in Whisparr, then run again. |
| Some files were not linked: they are on a different drive from the studio's or performer's folder. Nothing was copied.            | Whisparr has one folder per entry, and a folder is on one drive. Cove registers a studio on the drive most of its files are on, and leaves the files on the other drive where they are.                                                                                                                                                                                   |
| Some files were not linked: Whisparr has their scene under a different root folder from the files. Nothing was copied.            | Whisparr copies a file it imports across two root folders, so Cove leaves the file out rather than make a second copy. Check that each Cove library folder is matched to the right Whisparr root folder under [Folder paths in Whisparr](./settings#folder-paths-in-whisparr), then run **Link my files** again.                                                          |
| No files were linked: Whisparr has no root folder, so Cove could not check whether an import would copy the data.                 | Whisparr gave Cove no root folder, or Cove could not read them. Add a root folder in Whisparr's **Settings → Media Management**, in **Root Folders**, or check that Whisparr is reachable, then run **Link my files** again.                                                                                                                                              |
| Some files were not linked: Cove could not create a hard link to them. Give the account Cove runs as write access to those files. | See the Linux paragraph under this table.                                                                                                                                                                                                                                                                                                                                 |
| Nothing under \<folder\> was linked: Cove cannot write inside that library folder.                                                | Give Cove write access to that library folder. See [The library write access check fails](#the-library-write-access-check-fails).                                                                                                                                                                                                                                         |

**On Linux, Cove also has to be able to write the file it is linking.** The kernel refuses a second
name for a file the linking user neither owns nor may write. Your own library files are Cove's to
write, so this does not touch them. A file Whisparr downloaded belongs to Whisparr's user, which is
the ordinary arrangement when Cove and Whisparr run in separate containers, and Cove can only give
it a second name if the two share a user or a group with write access to it. Sharing the folder is
not enough.

### Linked and imported by Whisparr differ

Whisparr has not finished reading the studio's or performer's catalog, so it holds no entry yet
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

### A job result does not say whether files were linked

Monitoring a selection also links the files you own for every entity in it. Cove computes the job's
result line from the per-entity counts alone, so the line about the linking step never reaches it.
An entity Whisparr now monitors counts as succeeded whether or not its files were linked. To see
whether linking happens, run **Link my files** on one entity from its own menu, which shows the
result line when the job ends.

## The Whisparr button and the scene tab

### The Whisparr button or one of its items is unavailable

Cove shows one reason, not several. Open the button's menu to read it.

| What you see                                                                                                                       | What it means                                                                                                                                                 |
| ---------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| A sentence naming a setup check that failed.                                                                                       | See [A setup check fails](#a-setup-check-fails).                                                                                                              |
| Cove has no StashDB ID for this studio, and your Whisparr finds studios only by StashDB ID. Identify it against StashDB in Cove.   | See [Cove has no ID, or the wrong one, for an entity](#cove-has-no-id-or-the-wrong-one-for-an-entity).                                                        |
| This studio has more than one StashDB ID, naming different studios. Keep the right one and remove the others, on its page in Cove. | Cove has two IDs from the source your Whisparr uses naming different entities, so neither can be chosen.                                                      |
| Your Cove account does not have access to this studio. Nothing was sent to Whisparr.                                               | Your Cove account has no access to this entity, so nothing was sent to Whisparr for it.                                                                       |
| Cove could not reach Whisparr. Check that it is running.                                                                           | See [A page says Cove could not reach Whisparr](#a-page-says-cove-could-not-reach-whisparr).                                                                  |
| Cove could not read the Whisparr status. Reload the page to try again.                                                             | The read failed. The button is named **Whisparr: Unknown** rather than unmonitored, because not knowing is a different fact from Whisparr monitoring nothing. |
| Waiting for Whisparr…                                                                                                              | A gesture is still on its way. Every item is disabled until it settles.                                                                                       |

The first six are read when the page opens, so the menu opens with only the reason and no rows.
With Whisparr not connected, the menu says _Whisparr is not connected. Connect it in Settings →
Extensions → Whisparr Sync._, with a link to the Whisparr Sync settings tab.

### A press is refused with a sentence beneath the control

These reasons are one attempt not finishing, so the control stays pressable. Fix the cause and press
again. Except where the table says otherwise, nothing was sent, nothing was changed and no
background job started. The same sentences follow **Monitor**, **Unmonitor** and a change of scope,
as well as the three items.

A scene tab states five of these beneath its controls: the quality profile, root folder and folder
reasons on Add, and _Whisparr refused this_ and _The request did not finish_ on any control.

| What you see                                                                                                                           | What it means                                                                                                                                                                                                                    |
| -------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr has no quality profile. Add one there and try again.                                                                          | On a press that adds. Cove reads the quality profile before the root folder, so an instance offering neither names the quality profile.                                                                                          |
| Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.                                                        | On a press that adds.                                                                                                                                                                                                            |
| Whisparr refused this. Nothing was changed. The reason is in Whisparr's System → Log Files.                                            | Whisparr declined. When Whisparr answers the read the page opens with this way, the sentence appears in the menu when you open it.                                                                                               |
| The request did not finish. Nothing was changed. Try again.                                                                            | The request did not reach your Whisparr.                                                                                                                                                                                         |
| This is no longer in Whisparr. Reload for its current state.                                                                           | On **Search all monitored** and **Add my scenes**. Whisparr has nothing under the entry it had when the page opened. Reload the page.                                                                                            |
| Whisparr's answer was too large to read. Reload for its current state.                                                                 | On any read or press. This extension's own limit, not a fault in your instance. A later press may be answered with less.                                                                                                         |
| Whisparr took the change but does not report it. Reload for its current state.                                                         | The one case where something did happen. Whisparr accepted the change, and the read straight afterwards does not show it, so what Whisparr now holds is unknown. In a selection run the same entity counts as failed.            |
| Cove does not know this folder's path in Whisparr. Enter it under "Folder paths in Whisparr" in Settings → Extensions → Whisparr Sync. | On a press that adds. The files are in a Cove library folder that is not matched to one of your Whisparr's root folders. Enter the path under [Folder paths in Whisparr](./settings#folder-paths-in-whisparr), then press again. |

### A scene tab control is unavailable

The reason is the second half of the control's name. Hover it, or read it with a screen reader.

| What you read                                                                                                   | When                                                  |
| --------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------- |
| A sentence naming a setup check that failed.                                                                    | On all four, until every setup check passes.          |
| This scene is already in Whisparr.                                                                              | On Add, once the scene is in your Whisparr.           |
| Add this to Whisparr before monitoring it.                                                                      | On Monitor, while your Whisparr has no entry.         |
| Add this to Whisparr before searching for it.                                                                   | On Search now, while your Whisparr has no entry.      |
| This scene is excluded in Whisparr, so Cove will not add, monitor or search for it. Remove the exclusion first. | On Add, Monitor and Search now, on an excluded scene. |
| Cove could not read the Whisparr status.                                                                        | On all four, while the state is unknown.              |
| Waiting for Whisparr…                                                                                           | On all four, while any one press is on its way.       |

After a refused Add, Add stays unavailable with the same reason until you press another control or
open the scene again.

Some reasons cover the whole tab. The tab then shows only the reason, with no state, no facts and
no controls: Whisparr is not connected, Cove has no ID for the scene from the metadata source your
Whisparr uses, Cove has more than one ID from that source naming different scenes, or your Whisparr
could not be reached or declined the read.

### Search now finds nothing

Cove does not read your Whisparr's indexer list and disables no control for it. With no indexer
configured, a search reaches your Whisparr and finds nothing, and Cove does not explain why.
Whisparr's own screens do.

### Cove has no ID, or the wrong one, for an entity

Whisparr identifies against one metadata source, StashDB or ThePornDB, which you choose in
Whisparr. So which ID an entity needs depends on the source your Whisparr uses, and an ID from
the other source does not count. Studio and performer pages show the entity's link chips, so you can
see there which IDs Cove has.

- **No ID.** Identify the entity against the source your Whisparr uses, on its page in Cove.
- **Several IDs naming different entities.** Keep the right one and remove the others.
- **A wrong ID.** The Missing tab says _StashDB lists no scenes for this studio. Check that this
  studio has the right ID in Cove._ Check the ID on the studio's page in Cove and correct it, then
  press **Refresh**. A parent studio can say the same; see
  [A studio's Missing tab shows nothing](#a-studios-missing-tab-shows-nothing).

If you run your own metadata provider address, Cove reads it from the **Metadata provider
endpoints** option. See [Settings with no control on the page](./settings#settings-with-no-control-on-the-page).

## The Missing tab

### A studio's Missing tab shows nothing

A studio's tab lists only the scenes Whisparr files under that studio. Whisparr files each scene
under the one studio its metadata names, so a parent studio does not get the scenes of its
sub-studios. Some metadata sources list all of a network's scenes under its sub-studios. The parent
studio's tab then has no scenes and says the source lists no scenes for it.

To see those scenes, open the sub-studio's page in Cove. Cove's **Include sub-studio content**
toggle does not change this tab.

The tab says the same when the studio's ID in Cove names the wrong studio at the source. If the
studio is not a parent studio, check its ID on its page in Cove and correct it. Then press
**Refresh**.

### The Missing tab shows a message instead of scenes

The tab always says which of these it is in. Only the first five clear on a **Refresh**; the rest
need something changed or a wait. With Whisparr not connected, the tab shows only that message, with
no search, filters or buttons. The sentences below are as a studio page that uses StashDB shows them. The
tab names the source your Whisparr uses, and a performer page says "this performer".

![The Missing tab showing a message in place of scenes: Whisparr does not have this studio yet.](./img/missing-not-in-whisparr.jpg)

| What you see                                                                                                             | What to do                                                                                                                                   |
| ------------------------------------------------------------------------------------------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------- |
| Cove could not load this list. Try again shortly.                                                                        | Press **Refresh**.                                                                                                                           |
| Cove could not reach StashDB to check what is missing. Try again shortly.                                                | Press **Refresh**.                                                                                                                           |
| Cove could not read what Whisparr lists for this studio. Try again shortly.                                              | Press **Refresh**.                                                                                                                           |
| Cove could not read what you excluded in Whisparr, so this list may include scenes you excluded. Try again shortly.      | Press **Refresh**. The cards stay on screen.                                                                                                 |
| Cove could not check this just now. These are the last values it read.                                                   | Press **Refresh**. The cards stay on screen.                                                                                                 |
| Whisparr is still adding the scenes StashDB lists for this studio: 120 of about 480 so far. This list updates by itself. | Whisparr is reading the studio's catalog. Wait. The tab reads the list again by itself.                                                      |
| Whisparr lists 120 of about 480, because it was never asked for the rest. Listing them monitors and downloads nothing.   | Select **List every scene**. See [A studio or performer Whisparr added by itself](./missing#a-studio-or-performer-whisparr-added-by-itself). |
| Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.                                          | Connect it. See the [Settings reference](./settings).                                                                                        |
| Add StashDB in Settings → Data Sources & Data → Metadata Servers.                                                        | Add the metadata server there.                                                                                                               |
| Cove has no ID from StashDB for this studio. Identify it in Cove first.                                                  | Identify the studio against the source your Whisparr uses, on its page in Cove. An exact name match is tried as well.                        |
| Cove could not tell which studio, performer or tag this page is for.                                                     | Reload the page.                                                                                                                             |
| Whisparr does not have this studio yet, so it lists no scenes to compare against your library.                           | Select **Add to Whisparr…**. See [Browse what you do not own](./missing).                                                                    |
| Whisparr needs a quality profile and a root folder. Add both in Whisparr first.                                          | Shown after you select a row under **Add to Whisparr…**. Add a quality profile and a root folder in Whisparr, then select the row again.     |
| Whisparr did not add this studio. Nothing was changed; try again shortly.                                                | Shown after you select a row under **Add to Whisparr…**. Check that Whisparr is running, then select the row again.                          |
| Whisparr monitors only new releases for this studio, so it excludes the older scenes StashDB lists. …                    | See [Older scenes of a studio do not appear](#older-scenes-of-a-studio-do-not-appear).                                                       |
| No titles match that search.                                                                                             | Clear the search.                                                                                                                            |
| No scenes match these filters.                                                                                           | Clear the filters.                                                                                                                           |
| StashDB lists no scenes for this studio. Check that this studio has the right ID in Cove.                                | Open a sub-studio, or correct the ID. See [A studio's Missing tab shows nothing](#a-studios-missing-tab-shows-nothing).                      |
| You own every scene Whisparr lists for this studio.                                                                      | Nothing. Whisparr lists fewer scenes than StashDB counts, and the line under the bar says why.                                               |
| You own every scene StashDB lists for this studio.                                                                       | Nothing.                                                                                                                                     |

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
**Monitor new releases** and the tab has no scene to list, it says _Whisparr monitors only
new releases for this studio, so it excludes the older scenes StashDB lists._

Choosing **Monitor new releases** for a studio Whisparr already lists removes none of the scenes it
holds.

To get the older scenes:

1. On the studio's page, select the Whisparr button.
2. Select **Monitor all scenes**, then select **Monitor all scenes** in the confirmation.
3. In Whisparr, go to **Settings** → **Import Lists** → **Import List Exclusions** and remove the
   studio's scenes.
4. In Whisparr, open the studio and select **Refresh & Scan**. Whisparr then reads the studio's
   catalog again and adds the older scenes. Without this step it adds them only at its next daily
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
catalog you marked wanted, open the entity's **Missing** tab and select **Unmonitor all listed**. See
[Mark the whole list at once](./missing#mark-the-whole-list-at-once).

### A selection is refused

One gesture takes at most 1000 studios, performers or scenes, and 100 scenes for the videos
selection's **Search now** row. Select more and Cove refuses the whole gesture, says _Select 1000
or fewer at a time. Nothing was changed._ and changes nothing. Select fewer and repeat over the rest. A selection that lists every entity of a
kind reaches the limit on a library of any size.
