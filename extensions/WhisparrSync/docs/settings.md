---
id: settings
title: Settings reference
sidebar_position: 6
description: Every setting on the Whisparr Sync page, with what it does, its default and its valid values.
---

Select the gear icon at the top right of Cove, then **Extensions** and **Whisparr Sync** in
the menu at the left. After you connect Whisparr, the page shows these cards, from top to bottom:

- **Set up Whisparr Sync** while a [setup check](#setup-check) fails, or **Connected to Whisparr** when
  every check passes.
- **[Settings](#settings)**: what Whisparr Sync does.
- **[Connection](#connection)**: where Cove and Whisparr reach each other.
- **[Library sync](#library-sync)**: adds the scenes you have to Whisparr.

![The whole Whisparr Sync page in Cove's settings, with the cards Connected to Whisparr, Settings, Connection and Library sync.](./img/whisparr-sync-page.jpg)

Before you connect, the page shows only the setup steps. Two more cards can come first: a notice about
[Whisparr's own file renaming](#whisparrs-own-file-renaming), and the [files that did not reach your
library](./troubleshooting#files-that-did-not-reach-your-library).

## Setup check

Setup has three steps:

1. **Connect to Whisparr**: enter the [address and the API key](#whisparr-address-and-api-key), then
   select **Connect**. Cove tests them before it saves them. Connecting downloads nothing.
2. **Let Whisparr tell Cove about downloads**: **Connect** does this step too. If it is not done,
   select **Connect Whisparr to Cove**. See [Import webhook](#import-webhook).
3. **Check folders and Whisparr settings**: the step lists each check that fails or warns, with what
   to change. After you change something, select **Check again**.

If a check fails later, the steps come back. When the connection fails, the card is titled **Whisparr
Sync has stopped**.

**Every action that changes Whisparr is unavailable while a check fails.** It names the check that
failed. The settings, the badges and the lists still work, and so do **Count what would sync** and the
imports from Whisparr.

When no check fails, the **Connected to Whisparr** card takes the place of the steps. It shows:

- When the last [import](#import-webhook) reached Cove.
- **Next: add the scenes you have to Whisparr.** until the first [library sync](#library-sync).
- Each check marked **Warning**. A warning blocks nothing in Whisparr Sync.
- **Title search**, while Whisparr does not search by title. It blocks nothing either, and it matters
  only if your searches find nothing.
- What Whisparr itself reports, such as **Whisparr reports 2 messages**.
- The checks that passed and when they ran, such as **9 checks passed 12 min ago**. Select the line to
  list them.

**Check again** checks everything now.

### The checks

A root folder is a folder where Whisparr keeps its files. A library path is a folder that Cove scans. A
[hard link](./how-to/link-your-files#what-changes-on-disk) puts the same file in a second folder and
uses no extra space.

| Check                                              | Passes when                                                                                                                                                               |
| -------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Whisparr connection**                            | Whisparr answers at the stored address, accepts the API key and is Whisparr v5.                                                                                           |
| **Metadata source**                                | Whisparr reports StashDB or ThePornDB as its scene metadata source.                                                                                                       |
| **Cove metadata server** (warns only)              | Cove has a metadata server, with an API key, for the source Whisparr uses.                                                                                                |
| **Root folder**, one row per Whisparr root folder  | The root folder is one of Cove's library paths, or a folder inside one.                                                                                                   |
| **File renaming**                                  | Whisparr's **Automatically Rename Folders and Files** is off. While the Renamer extension is on, this check also warns when **Rename Movies** or **Rename Scenes** is on. |
| **Hard links**                                     | Whisparr's **Use Hardlinks instead of Copy** is on.                                                                                                                       |
| **Library write access**, one row per library path | Cove can write a file in the library path, make a hard link to it and recognize that link. Only for library paths that Whisparr uses.                                     |
| **Import webhook**                                 | Whisparr has Cove's import webhook.                                                                                                                                       |
| **Monitor New Items** (warns only)                 | Whisparr's **Monitor New Items** is on.                                                                                                                                   |
| **Title search** (warns only)                      | Whisparr's **Search Title Only**, **Search Studio Title** or **Search Title Date** is on.                                                                                 |

[A setup check fails](./troubleshooting#a-setup-check-fails) says how to fix each check. **File
renaming**, **Hard links** and **Title search** have a button that changes the setting in Whisparr for
you. Cove does not turn on the title search until you select it.

### Messages from Whisparr

These are the messages Whisparr shows under **System → Status**. They block nothing in Whisparr Sync.
Fix them in Whisparr.

A message that names **Cove Whisparr Sync** is about the import webhook. See [Whisparr cannot reach
Cove](./troubleshooting#whisparr-cannot-reach-cove).

### Whisparr's own file renaming

Whisparr can rename files, and so can the Renamer extension. While Renamer is on, Cove turns three
settings off in Whisparr's **Settings → Media Management**: **Rename Movies**, **Rename Scenes** and
**Automatically Rename Folders and Files**. A notice, **Renamer names your files**, says which. Select
**Dismiss** to remove it.

When you turn Renamer off, the notice says **Renamer is off** within a minute and has two buttons:

- **Turn on Whisparr's renaming** turns **Rename Movies** and **Rename Scenes** on again, if Cove
  turned them off.
- **Leave it off** changes nothing.

**Automatically Rename Folders and Files** must stay off, with or without Renamer. See [Who names a new
download](./how-to/use-with-renamer#who-names-a-new-download).

## Settings

A change is stored when you select **Save changes** in the bar at the bottom of the page. **Discard**
puts back what is stored.

| Setting                                 | What it does                                                                                                                                           | Default                           | Valid values                                                                                                                                |
| --------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------ | --------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------- |
| **Quality profile**                     | The profile of each studio, performer and scene Cove adds. It decides which files Whisparr accepts and when it gets a better one.                      | The first profile in Whisparr     | Any profile in Whisparr's **Settings → Profiles**.                                                                                          |
| **When Whisparr replaces a file**       | Sets which files the scene has in Cove after Whisparr delivers a new one.                                                                              | **Keep both files**               | **Keep both files**, **Keep only the new file**                                                                                             |
| **When you delete a file in Cove**      | Sets what Cove tells Whisparr about a scene when no video in Cove has it any more.                                                                     | **Unmonitor the scene**           | **Unmonitor the scene**, **Exclude it**, **Leave it monitored**                                                                             |
| **Link new files after each Cove scan** | After a scan, links the added files to the scenes Whisparr already has. See [the steps](./how-to/link-your-files#link-new-files-after-each-cove-scan). | Off                               | On, off                                                                                                                                     |
| **Performers shown in Whisparr**        | Sets which performers of your scenes Cove shows on Whisparr's **Performers** page.                                                                     | **Performers in scenes you have** | **Performers in scenes you have**, **Every performer in the scenes of linked studios and performers**, **Only performers you add yourself** |

### Quality profile

If you delete the chosen profile in Whisparr, the list says _no longer in Whisparr_. Cove then adds
nothing until you choose another one.

This setting changes nothing that is already in Whisparr. To change the profile there, see [a studio or
performer](./how-to/monitor-studio-or-performer#change-the-quality-profile) or [a
scene](./how-to/control-scenes#change-the-quality-profile-of-a-scene).

### When Whisparr replaces a file

Cove deletes no file with either choice. With **Keep both files**, the scene plays the old file until
you choose the new one. [The old file stays after an
upgrade](./troubleshooting#the-old-file-stays-after-an-upgrade) has the steps.

What Whisparr does to the old file depends on where it came from:

- **Cove linked it.** Whisparr deletes only its hard link. The old file stays in your library folder
  and uses space.
- **Whisparr downloaded it, and Cove did not link it.** Whisparr deletes it, or moves it to its
  recycling bin. The scene then plays the new file with both choices.

When both files would have the same name, Cove adds a code to the new one, such as
`Scene (38-100).mp4`.

### When you delete a file in Cove

Whisparr downloads a monitored scene again when its file is gone. So after you delete the file of a
scene that Cove linked, or that Cove imported from Whisparr, a job tells Whisparr:

- **Unmonitor the scene**: Whisparr stops downloading it by itself. **Monitor all scenes** on its studio
  or performer can monitor it again.
- **Exclude it**: the scene is unmonitored and goes on Whisparr's exclusion list. It stays out until you
  remove the exclusion.
- **Leave it monitored**: Cove tells Whisparr nothing, so Whisparr can download the scene again.

With each choice, Cove removes its hard link to the deleted file, and the disk space is free. Cove
deletes nothing in Whisparr.

- **Another video has the same scene.** Whisparr is told nothing. This is so after you merge two videos,
  or delete one of two copies. If Whisparr has only the deleted file, its hard link stays until a library
  sync gives Whisparr the other file.
- **The video has more than one file.** Whisparr is told only when all of them are deleted. If you delete the
  video in Cove and keep one of its files, Whisparr is told nothing.
- **Whisparr did not take the change.** The next Cove scan or library sync tries again.
- **Cove could not delete the file.** The video is gone from Cove, but the file is still on disk. Cove tries
  again by itself, and the first Cove scan or library sync after it succeeds tells Whisparr. Cove needs
  write access to the folders that Whisparr makes. In Docker, [run Cove as the same user as
  Whisparr](troubleshooting.md#give-coves-container-write-access). On Windows, a program that has the file
  open can also stop Cove.
- **The drive with the file is not connected.** Its folder is then missing or empty, and Whisparr is told
  nothing. The first library sync with the drive does the work. The job checks the library path and the
  first folder in it. If a drive is mounted deeper, add its folder as a library path. Connect every drive
  before you run **Clean**, because Cove can then delete the videos on a missing drive from your library.
- **Cove cannot look for the file.** Whisparr is told nothing if Cove may not open the folder of the file, or
  if Whisparr has the file in a folder that is in none of your library paths. Correct that, then run a library
  sync.
- **You deleted a folder directly in a library path, outside Cove.** Cove cannot tell this from a drive that
  is not connected, so Whisparr is told nothing about the files Cove imported from it. Unmonitor or exclude
  their scenes yourself.
- **The file has another name or folder.** Whisparr is told nothing if Whisparr has the file there, such as
  after Whisparr renamed or upgraded it. If you moved or renamed the file yourself outside Cove, scan the
  library before you run **Clean**. If you do not, Cove takes the file as deleted.
- **Cove linked a file that is less than an hour old.** The link stays, and the job after the next deleted
  video, the next Cove scan or the next library sync does the work. If Cove imported the file from
  Whisparr, Whisparr is told at once and only the link stays.
- **You deleted other videos shortly before.** Each job reads all the hard links, which takes time in a
  large library. A delete soon after a job starts a new one only for a file that Cove imported from
  Whisparr. The next Cove scan, library sync or later delete does the rest.
- **Whisparr downloaded the file into `.wsync` itself.** Cove tells Whisparr, but that file stays. Delete it
  in Whisparr too.
- **You corrected the ID of the video.** Cove tells Whisparr about the scene with the old ID if Cove
  imported the file for that scene, or if you did not select **Link my file** after the correction.
  Unmonitor or exclude the right scene yourself.
- **The file was linked for two scenes.** Cove removes no link. It tells Whisparr only about the scene that
  it imported the file for. See [A deleted
  file still takes space](./troubleshooting#a-deleted-file-still-takes-space).

The job is **Clean up after deleted files**, under **Settings → Operations → Jobs**.

### Link new files after each Cove scan

If you add the ID of a video later, the job links its file then. If you correct an ID that was already
there, select **Link my file** on the video's **Whisparr** tab.

### Performers shown in Whisparr

This setting changes only Whisparr's own **Performers** page. It downloads and monitors nothing. If you
are not sure, keep the default.

Cove shows performers when it links the files of a studio or performer, and when Whisparr imports a
file. To show them after a library sync, **Link my file** or the job after a Cove scan, select **Link my
files** on the studio or performer.

## Connection

**Change** at the right of a row opens its form. The card is not shown while the connection check
fails. The address and the API key are then in the first setup step.

### Whisparr address and API key

These fields are stored when you select **Save changes** in the bar at the bottom of the page.

| Setting                  | What it does                                                            | Default                                | Valid values                                                                                  |
| ------------------------ | ----------------------------------------------------------------------- | -------------------------------------- | --------------------------------------------------------------------------------------------- |
| **Whisparr address**     | The address Cove reaches Whisparr on.                                   | Empty                                  | An address with `http://` or `https://` and the port, such as `http://whisparr:6969`.         |
| **API key**              | Lets Cove use Whisparr. Copy it from Whisparr's **Settings → General**. | None stored                            | Whisparr's API key. Leave it blank to keep the stored key. A new address needs the key again. |
| **Whisparr web address** | Where your browser opens Whisparr. The links to Whisparr use it.        | Empty, which uses the Whisparr address | An address with `http://` or `https://` and the port, such as `http://localhost:6969`.        |

If Cove runs in a container, `localhost` is that container. Use Whisparr's container name or the
computer's IP address, and enter the address your browser uses in **Whisparr web address**. That field
is under **My browser opens Whisparr at a different address**. A warning shows when Cove reaches Whisparr
by a container name and that field is empty, because the links to Whisparr then do not open.

- **Test connection** tests what is in the fields and does not save them. [Test connection
  fails](./troubleshooting#test-connection-fails) says what each answer means.
- **Key stored** means that Cove has a key. The page never shows it.
- **Clear stored key** removes the key when you save. **Keep stored key** undoes that before you save.

If you connect another Whisparr, Cove tells only that one about the videos you delete. The first Whisparr is
not told, also not after you connect it again. If you still use it, unmonitor or exclude those scenes there
yourself. If you do not, it can download them again.

### Import webhook

The webhook is a message that Whisparr sends to Cove when it imports a file. Cove then adds the file to
your library. **Connect** sets it up: Whisparr tries the address your browser uses for Cove, then each
address of the computer Cove runs on. Cove gives Whisparr the webhook at the first one that works.

| Setting                                | What it does                                        | Default                                    | Valid values                                                                              |
| -------------------------------------- | --------------------------------------------------- | ------------------------------------------ | ----------------------------------------------------------------------------------------- |
| **Address Whisparr can reach Cove at** | The address of Cove, as Whisparr sees it, and port. | The address Whisparr last reached Cove at. | An address with `http://` or `https://` and the port, such as `http://192.168.1.10:5073`. |

To change the address:

1. Under **Connection**, select **Change** beside **Import webhook**.
2. In **Address Whisparr can reach Cove at**, enter the address.
3. Select **Try this address**. It takes effect at once, when Whisparr can reach it.

In the second setup step, the field shows only after Whisparr could not reach Cove. See [Whisparr
cannot reach Cove](./troubleshooting#whisparr-cannot-reach-cove).

#### Add the webhook yourself

You need this only when Cove cannot add it.

1. In Cove, open **Add the webhook in Whisparr yourself**. Where it is depends on the second setup step:
   - **The step is not done.** It is in that step, but only after Cove tried to add the webhook and could
     not. If you do not see it, select **Connect Whisparr to Cove** first.
   - **The step is done.** It is under **Connection**, after you select **Change** beside **Import
     webhook**.
2. In Whisparr, go to **Settings → Connect** and select the card with the plus sign.
3. Select **Webhook**, at the end of the list. Leave **On Import** and **On Upgrade** on.
4. In Cove, select **Copy URL**. In Whisparr, paste the URL into **Webhook URL**, further down the form.
5. In Whisparr, under **Headers**, enter in **Key** the header name that Cove shows. In Cove, select
   **Copy header value**. In Whisparr, paste it in **Value**.

   ![In Whisparr, the plus card under Connections, Webhook at the end of the list, then the form with Webhook URL and Headers.](./img/webhook-in-whisparr.webp)

6. In Whisparr, select **Save**. Whisparr calls the URL first, and saves only when Cove answers.
7. In Cove, select **Check again**. If the page has no such button, wait one minute, then reload the
   page. The second setup step is then done.

#### When the last import arrived

The page shows one of these lines:

- _Last import: 10 min ago._ Whisparr's **Test** does not count.
- _No import yet._ This is correct until Whisparr imports something. If it did import something, see [A
  download does not appear in Cove](./troubleshooting#a-download-does-not-appear-in-cove).

### Library paths

The same folder can have a different path in Cove and in Whisparr, for example when each runs in its
own container. Cove finds the path in Whisparr by itself when it can. Change a path only when Cove asks
for one or found the wrong one.

1. Under **Connection**, select **Show** beside **Library paths**.
2. Beside the library path, select **Change**. A path that Cove needs shows the field already.
3. In **Path in Whisparr**, enter the path at which Whisparr has this folder, such as `/videos`.
4. Select **Save**. Cove checks the path with Whisparr and stores it at once.

   ![On the Connection card, Show opens the library paths. Change opens the field, and Save stores the new path.](./img/change-library-path.webp)

5. To use the path for scenes already in Whisparr, run a [library sync](#library-sync).

To let Cove find the path again, select **Change**, then **Remove this path**. While a missing path
keeps setup from finishing, the third setup step has the same fields.

| The line says                    | What it means                                                                                                                         |
| -------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------- |
| A path                           | Whisparr has your files at this path. **Set by you** marks a path you entered.                                                        |
| Not found, no path needed        | Cove did not find this folder in Whisparr. Set a path only if Whisparr uses the folder.                                               |
| No scanned video, no path needed | Cove has scanned no video in this folder yet, and nothing needs it.                                                                   |
| **Needs a path**                 | Cove found this folder at no path in Whisparr, or at more than one. Enter the right path. **Paths Cove tried** lists what Cove tried. |
| **Needs a scanned video**        | Cove has no video in this folder to look for in Whisparr. Add one video to it and scan the library, then select **Check again**.      |
| Cove could not read this path.   | Whisparr did not answer. Check that it is running, then select **Check again**.                                                       |
| No longer a Cove library path    | The folder is no longer a library path in Cove. Select **Remove this path**.                                                          |

_Whisparr does not have this folder's files at /videos. Check the path and save again._ means that
nothing was stored.

### Which root folder an add uses

Cove chooses the folder. It adds a studio, performer or scene in the Whisparr root folder that holds
most of its files. One with no files goes to the first root folder Whisparr can open.

Cove adds nothing, and says why, in two cases:

- **Cove does not know the path of the folder in Whisparr.** Enter it under [Library
  paths](#library-paths).
- **Whisparr has no root folder for the files.** Add one in Whisparr's **Settings → Media
  Management**.

## Library sync

Library sync adds the scenes you have to Whisparr and links your files to them. It downloads nothing,
unless you also monitor the scenes.

1. Select **Count what would sync**. The card then shows how many of your scenes are **Not yet in
   Whisparr**, **Already in Whisparr** and **Skipped, no StashDB ID** (or ThePornDB).
2. Optional: turn on **Also monitor your scenes in Whisparr**. Whisparr can then download better copies
   of them, if the quality profile allows upgrades. It is off each time you open the page.
3. Select **Sync library to Whisparr**, then confirm.

![The Library sync card after a count, with the three figures and the monitor switch off.](./img/library-sync.jpg)

The sync shows how many scenes are done, and about how long is left once Cove can estimate it. A count of
more than 1,000 scenes also shows how far it is. You can leave the page. When the sync ends, its
[result](#what-the-sync-result-says) is under **Settings → Operations → Jobs**. The card shows it too, if
you stay on the page.

A large library can take hours, and a first sync of several hundred thousand videos can take days. You
can keep using Cove. If you restart Cove, the sync stops. Start it again: it does not add a scene twice.

- A skipped video has no ID from the metadata source Whisparr uses. See [Add an
  ID](./troubleshooting#add-an-id).
- A scene you excluded in Whisparr stays excluded. The count shows it under **Not yet in Whisparr**.
- A scene Whisparr excluded by itself because of its release date is added.
- _Nothing to add. The sync only checks for deleted or replaced files._ Every scene is in Whisparr with a
  file. You can still run the sync, for example after you [converted a
  video](./how-to/link-your-files#convert-a-video-you-linked), or when Whisparr was not running while you
  [deleted files](#when-you-delete-a-file-in-cove).
- _The last sync did not finish. Run it again._ Cove stopped or restarted during the sync, and the sync does
  not go on by itself. Count again and start it again. It adds nothing twice.
- After a first sync, run it again. See [Link the files a first sync
  missed](./troubleshooting#link-the-files-a-first-sync-missed).

### What the sync result says

The result counts the scenes, then the linked files, such as _120 scenes added, 30 already in Whisparr,
4 refused by Whisparr._ A figure that is zero is left out.

| Figure                    | What it counts                                                                                                                                                                                                                                                                                                                                                                                              |
| ------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| scenes added              | Scenes Whisparr did not have.                                                                                                                                                                                                                                                                                                                                                                               |
| already in Whisparr       | Scenes Whisparr had. Cove links their files.                                                                                                                                                                                                                                                                                                                                                                |
| moved to another folder   | Scenes Whisparr had, which Cove pointed to their folder in `.wsync`. None of your files move.                                                                                                                                                                                                                                                                                                               |
| excluded in Whisparr      | Scenes on Whisparr's exclusion list. They stay excluded.                                                                                                                                                                                                                                                                                                                                                    |
| refused by Whisparr       | Scenes Whisparr did not accept. Cove's log names them, with the reason.                                                                                                                                                                                                                                                                                                                                     |
| not confirmed by Whisparr | Scenes for which Whisparr gave no clear answer. Whisparr can have added them. Run the sync again. Cove's log names them.                                                                                                                                                                                                                                                                                    |
| not added to Whisparr     | Scenes with files only in library paths that have no Whisparr root folder. Whisparr would copy their files instead of linking them.                                                                                                                                                                                                                                                                         |
| monitored, not monitored  | With **Also monitor your scenes in Whisparr** on: the scenes that are monitored now, and the ones that are not. A scene whose file could not be linked, or for which Whisparr has no file after the import, is not monitored, because Whisparr would download it again. The same applies while Whisparr still imports the file. Run the sync again later, with **Also monitor your scenes in Whisparr** on. |

For _refused by Whisparr_ and _not confirmed by Whisparr_, open **Settings → System Info → Logs** in
Cove. Each line has the ID of the scene in the metadata source, the number in the address of its video
page in Cove, and what Whisparr answered. Cove leaves folders and names out of that answer. To see it in
full, look in Whisparr under **System → Log Files**. After a sync with very many such scenes, the log
names only the first ones. That page shows only the newest lines of the log. The older ones are in the
`logs` folder of Cove's data folder.

For _not added to Whisparr_, the result names the library path. Add a root folder for it in Whisparr,
then run the sync again. To keep those scenes out of Whisparr, do nothing.

### What the linking figures mean

Every job that links files or changes several scenes, studios or performers reports with these figures.
_Imported by Whisparr_ means that Whisparr accepted your file, not that it downloaded one. When it is
lower than _files linked_, read the sentence after the figures, then see [A job says some files were not
linked](./troubleshooting#a-job-says-some-files-were-not-linked). After a repeated library sync, a lower
number is normal, because Whisparr already had the other files.

| Figure                              | What it counts                                                                                                                                                                    |
| ----------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| files linked                        | Your files that have their hard link, from this job or an earlier one.                                                                                                            |
| imported by Whisparr                | Files Whisparr accepted from this job. It imports them after that. A file it already had counts too, but not in a library sync. A repeated sync can say 0.                        |
| folders created                     | Folders Cove made in `.wsync`, one for each scene.                                                                                                                                |
| refused by Whisparr                 | Changes Whisparr did not accept. The reason is in Whisparr, under **System → Log Files**.                                                                                         |
| not confirmed by Whisparr           | Changes for which Whisparr gave no clear answer. It can have made them. A change that you replaced with a newer one during the job counts too.                                    |
| skipped                             | Cove sent nothing. For an action on a selection, the reason is in parentheses, such as _not in Whisparr_, _excluded_, _not monitored_ or _no StashDB ID_.                         |
| not imported                        | Files Whisparr did not take. The reason is in Whisparr, under **System → Log Files**.                                                                                             |
| links removed                       | Hard links Cove removed, because you deleted or replaced the file, or moved it to another drive or library path.                                                                  |
| waiting for a later job             | Hard links of deleted files that changed in the last hour, links Cove could not read or remove, and links it keeps because the video is in Cove and Whisparr can still need them. |
| performers listed in Whisparr       | Performers Cove made visible in Whisparr. See [Performers shown in Whisparr](#performers-shown-in-whisparr).                                                                      |
| scenes unmonitored, scenes excluded | Scenes Cove changed in Whisparr because you deleted their files. See [When you delete a file in Cove](#when-you-delete-a-file-in-cove).                                           |
| scenes Whisparr did not change      | Scenes whose files you deleted, but Whisparr did not answer or refused the change. Their hard links stay, and a later job tries again.                                            |

A figure that is zero is left out, except _imported by Whisparr_.

## What Whisparr Sync connects to

- **Whisparr**, with the API key you enter. Cove stores the key and never sends it to your browser.
- **The metadata source Whisparr uses**, StashDB or ThePornDB, with the key Cove already has for it.
  Cove reads scene counts, names, details and covers there. Your browser loads the covers on the
  **Missing** tab from that source.
- **Whisparr calls Cove** when it imports a file. Cove refuses a call without the secret that it
  gave Whisparr.

## Who can open and change these settings

Cove's owner account can do everything here. Any other account needs these permissions in its role:

| To do this                                                                                | The role needs                                                         |
| ----------------------------------------------------------------------------------------- | ---------------------------------------------------------------------- |
| See Whisparr Sync anywhere in Cove.                                                       | Permission to view extensions (`extensions.read`).                     |
| Open this page.                                                                           | Permission to change application settings (`system.settings.write`).   |
| Read what Whisparr has, on this page, the dashboard, and in the rest of Cove.             | The **Videos** view permission (`videos.read`).                        |
| Read Whisparr's own messages, and _Whisparr's reason_ for a failed download.              | The **Files** view permission (`files.read`).                          |
| See the folder paths in the setup checks.                                                 | Permission to configure extensions (`extensions.configure`).           |
| Save this page, and use its buttons.                                                      | Permission to configure extensions (`extensions.configure`).           |
| Add, monitor or search for scenes, studios and performers, exclude scenes, or link files. | Permission to use Whisparr Sync (`com.alextomas955.whisparrsync.use`). |

The result of an action can name a library path, and the path of the same folder in Whisparr. An account
that cannot see the folder paths in the setup checks can read them there.

No default Viewer or Member role has `system.settings.write`, `extensions.configure` or
`com.alextomas955.whisparrsync.use`. Cove gives the Admin role the
permission to use Whisparr Sync. An Admin role that Cove 1.9.0 made can lack the others. Use the owner
account for them, or a role of your own.

Cove adds the permission to use Whisparr Sync when it starts. After you install Whisparr Sync, restart
Cove once. Cove's built-in roles cannot be edited. In **Settings → Security & Access → Roles**, select **New
role**, or edit a role you made, and select the permission under **Whisparr Sync**. Then give that role to
the account, beside the role it already has. The owner account can use Whisparr Sync without the restart.

## Uninstall Whisparr Sync

Cove keeps an extension's data when you uninstall it. To also remove the API key and the webhook:

1. On this page, under **Connection**, select **Change** beside **Whisparr address and API key**, then
   select **Clear stored key**.
2. Select **Save changes**.
3. In Whisparr, go to **Settings → Connect** and select **Cove Whisparr Sync**, or the name you gave
   the webhook.
4. Select **Delete**, then select **Delete** in the confirmation.
5. In Cove, go to **Settings → Extensions → Installed Extensions**.
6. Beside **Whisparr Sync**, select **Uninstall**, then select **Uninstall** in the confirmation.

This stays:

- The other settings and the webhook secret, in Cove's database. They come back if you install Whisparr
  Sync again.
- The `.wsync` folders in your library paths. Keep them while you use Whisparr with this library,
  because Whisparr reads the linked files through them.
- Whisparr's rename settings, as Cove left them. Turn them on in Whisparr's **Settings → Media
  Management** if you want them.
