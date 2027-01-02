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
- **[Pause downloads](#pause-downloads)**: stops new downloads in Whisparr, and starts them again.
- **[Library sync](#library-sync)**: adds the scenes you have to Whisparr.

![The whole Whisparr Sync page in Cove's settings, with the cards Connected to Whisparr, Settings, Connection, Pause downloads and Library sync.](./img/whisparr-sync-page.jpg)

Before you connect, the page shows only the setup steps. Two more cards can come first: a notice about
[Whisparr's own file renaming](#whisparrs-own-file-renaming), and a bar that says how many [things are waiting
for you](./troubleshooting#things-that-are-waiting-for-you).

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

**While a check fails, every action that changes Whisparr is unavailable, except [Pause downloads](#pause-downloads)
and Resume downloads.** These two need only the connection. Each unavailable action names the check that failed.
The settings, the badges and the lists still work, and so do **Count what would sync** and the imports from
Whisparr.

When no check fails, the **Connected to Whisparr** card takes the place of the steps. It shows:

- When the last [import](#import-webhook) reached Cove.
- **Link in question**, with the number of videos, only when [Cove finds a better
  scene](./how-to/control-scenes#when-cove-finds-a-better-scene) for one of them.
- **Next: add the scenes you have to Whisparr.** until the first [library sync](#library-sync).
- Each check marked **Warning**. A warning blocks nothing in Whisparr Sync.
- **Title search**, while Whisparr does not search by title. It blocks nothing either, and it matters
  only if your searches find nothing.
- What Whisparr itself reports, such as **Whisparr reports 2 messages**.
- The checks that passed and when they ran, such as **9 checks passed 12 min ago**. Select the line to
  list them.

**Check again** checks everything now.

### The checks

A root folder is a folder where Whisparr keeps its files. A library path is a folder that Cove scans. A hard
link puts the same file in a second folder and uses no extra space. With it, a download can be in your library
while its torrent still seeds.

| Check                                             | Passes when                                                                                                                                                                             |
| ------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Whisparr connection**                           | Whisparr answers at the stored address, accepts the API key and is a Whisparr v5 that is new enough.                                                                                    |
| **Metadata source**                               | Whisparr reports StashDB or ThePornDB as its scene metadata source.                                                                                                                     |
| **Cove metadata server** (warns only)             | Cove has a metadata server, with an API key, for the source Whisparr uses.                                                                                                              |
| **Root folder**, one row per Whisparr root folder | The root folder is one of Cove's library paths, or a folder inside one.                                                                                                                 |
| **File renaming**                                 | Whisparr's **Automatically Rename Folders and Files** is off. While the Renamer extension is on, this check also warns when **Rename Movies** or **Rename Scenes** is on.               |
| **Scene folders**                                 | Whisparr's **Scene Folder Format** has no folder for each scene. If it has one and you delete a scene with its files in Whisparr, Whisparr deletes your other videos in the folder too. |
| **Hard links** (warns only)                       | Whisparr's **Use Hardlinks instead of Copy** is on.                                                                                                                                     |
| **Import webhook**                                | Whisparr has Cove's import webhook.                                                                                                                                                     |
| **Monitor New Items** (warns only)                | Whisparr's **Monitor New Items** is on.                                                                                                                                                 |
| **Title search** (warns only)                     | Whisparr's **Search Title Only**, **Search Studio Title** or **Search Title Date** is on.                                                                                               |

[A setup check fails](./troubleshooting#a-setup-check-fails) says how to fix each check. **File
renaming**, **Scene folders**, **Hard links** and **Title search** have a button that changes the setting in
Whisparr for you. The button for **Scene folders** also adds the date to **Standard Scene Format** if that has no
date and no scene ID. Cove changes nothing until you select a button.

### Messages from Whisparr

These are the messages Whisparr shows under **System → Status**. They block nothing in Whisparr Sync.
Fix them in Whisparr. While Cove has downloads [paused](#pause-downloads), its messages about that are left out.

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

| Setting                            | What it does                                                                                                                                        | Default                           | Valid values                                                                                                                                |
| ---------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------- |
| **Quality profile**                | The profile of each studio, performer and scene Cove adds. It decides which files Whisparr accepts and when it gets a better one.                   | The first profile in Whisparr     | Any profile in Whisparr's **Settings → Profiles**.                                                                                          |
| **When Whisparr replaces a file**  | Sets what Cove does with other files of the scene after Whisparr delivers a new one.                                                                | **Keep other files of the scene** | **Keep other files of the scene**, **Keep only the new file**                                                                               |
| **When you delete a file in Cove** | Sets what Cove tells Whisparr about a scene when no video in Cove has it any more.                                                                  | **Unmonitor the scene**           | **Unmonitor the scene**, **Exclude it**, **Leave it monitored**                                                                             |
| **When a new video gets its ID**   | Sets what Cove tells Whisparr about a new video once Cove knows its scene. See [the steps](./how-to/link-your-files#sync-new-videos-automatically). | **Do nothing**                    | **Do nothing**, **Tell Whisparr, but do not add the scene**, **Tell Whisparr, and add the scene**                                           |
| **Performers shown in Whisparr**   | Sets which performers of your scenes Cove shows on Whisparr's **Performers** page.                                                                  | **Performers in scenes you have** | **Performers in scenes you have**, **Every performer in the scenes of linked studios and performers**, **Only performers you add yourself** |

### Quality profile

If you delete the chosen profile in Whisparr, the list says _no longer in Whisparr_. Cove then adds
nothing until you choose another one.

This setting changes nothing that is already in Whisparr. To change the profile there, see [a studio or
performer](./how-to/monitor-studio-or-performer#change-the-quality-profile) or [a
scene](./how-to/control-scenes#change-the-quality-profile-of-a-scene).

### When Whisparr replaces a file

Whisparr deletes the file that it replaces, also when it was your own, or moves it to its recycling bin. The
video in Cove then has the new file, with both choices.

The choice matters when Whisparr did not have the file, so that both files are there after the download. Cove
deletes neither:

- **Keep other files of the scene**: the scene plays the old file until you choose the new one. [Both files stay after a
  download](./troubleshooting#both-files-stay-after-a-download) has the steps.
- **Keep only the new file**: the video has only the new file. The old one stays on the disk.

A feature movie can be in several files. With both choices, its video keeps every file that Whisparr did not
delete.

### When you delete a file in Cove

Whisparr downloads a monitored scene again when its file is gone. So after you delete the file of a
scene that Cove linked, or that Cove imported from Whisparr, a job tells Whisparr:

- **Unmonitor the scene**: Whisparr stops downloading it by itself. **Monitor all scenes** on its studio
  or performer can monitor it again.
- **Exclude it**: the scene is unmonitored and goes on Whisparr's exclusion list. It stays out until you
  remove the exclusion.
- **Leave it monitored**: Cove tells Whisparr nothing, so Whisparr can download the scene again.

The same choice applies to a feature movie that Cove imported from Whisparr.

Cove deletes nothing in Whisparr.

- **Another video has the same scene.** The scene stays as it is, and Whisparr gets the file of the other video.
  This is so after you merge two videos with the same ID, or delete one of two copies. A feature movie that has
  the ID of the scene does not count.
- **The video has more than one file.** Whisparr is told only when all of them are deleted. If you delete the
  video in Cove and keep one of its files, Whisparr is told nothing. A merge that removes the files of the
  merged video from Cove counts as deleting that video.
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
  The job is **Clean up after deleted files**, under **Settings → Operations → Jobs**.

### When a new video gets its ID

The ID must come from the source that Whisparr uses, StashDB or ThePornDB. It does not matter whether Cove's
research or **Identify** finds it, or you type it. A video without that ID waits until it gets one.

- **Do nothing** tells Whisparr nothing.
- **Tell Whisparr, but do not add the scene** links the file if Whisparr has the scene. If Whisparr does not have it, the
  video is skipped. Choose this if Whisparr should have only the studios, performers and scenes that you add
  yourself.
- **Tell Whisparr, and add the scene** links the file too. If Whisparr does not have the scene, Cove adds it first,
  unmonitored. A scene that you excluded is not added. Choose this if Whisparr should have all your new
  videos.

No choice downloads anything. The last two differ only for a scene that Whisparr does not have yet.

Only files that Cove adds after you save the setting are covered, also a new file of an older video. For older
files, run a [library sync](#library-sync). If you later change from **Tell Whisparr, but do not add the scene** to
**Tell Whisparr, and add the scene**, scenes that were left out before are not added. A library sync adds those too.

When an ID of such a video changes, Cove looks at its scene again. A scene that you removed from Whisparr is then
added again, so exclude a scene that you want to keep out.

If you change an ID that was already there, [the file goes to the other
scene](./how-to/link-your-files#change-the-id-of-a-video), also with **Do nothing**.

### Performers shown in Whisparr

This setting changes only Whisparr's own **Performers** page. It downloads and monitors nothing. If you
are not sure, keep the default.

Cove shows performers when it links the files of a studio or performer, and when Whisparr imports a
file. To show them after a library sync, **Link my file**, a sync of selected videos or the job for new videos,
select **Sync my scenes** on the studio or performer.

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

If you change the address while downloads are [paused](#pause-downloads), the pause stays, and you can resume
at the new address. If the new address is another Whisparr, select **Resume downloads** before you change it.
If you forgot, save the old address again and resume there, before you select **Pause again** or **Resume
downloads** at the new one.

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

Under it, _Link in question: 1 video._ shows only when [Cove finds a better
scene](./how-to/control-scenes#when-cove-finds-a-better-scene) for a video.

#### What Cove fills in after an import

Cove adds a download with its details from the metadata source that Whisparr uses. It then scans the new
file and starts its own **Research** for the video. The job is called _Researching videos_, under
**Settings → Operations → Jobs**. It asks the metadata servers you set in Cove.

- It fills in only what is missing, such as the ThePornDB ID. It replaces no title, date, studio,
  performer or tag. A video that has tags gets no more tags, and the same applies to performers.
- When it is sure of the scene, it also marks the video as organized, if you turned on **Mark researched videos
  as organized** in Cove, under **Settings → Data Sources & Data → Research & Batch Defaults**. If your Cove
  does not show that option, it does not mark the video.
- If the file seems to be another scene than Whisparr said, Cove changes nothing and [puts the video in
  its list of links in question](./how-to/control-scenes#when-cove-finds-a-better-scene).
- If you restart Cove before the job starts, it starts after the restart.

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

| The line says                                                                        | What it means                                                                                                                         |
| ------------------------------------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------- |
| A path                                                                               | Whisparr has your files at this path. **Set by you** marks a path you entered.                                                        |
| Not found, no path needed                                                            | Cove did not find this folder in Whisparr. Set a path only if Whisparr uses the folder.                                               |
| No scanned video, no path needed                                                     | Cove has scanned no video in this folder yet, and nothing needs it.                                                                   |
| Cove does not find this folder's newest videos on disk, so it cannot check the path. | Connect the folder's drive. If the videos are gone, add one video to the folder and scan the library. Then select **Check again**.    |
| **Needs a path**                                                                     | Cove found this folder at no path in Whisparr, or at more than one. Enter the right path. **Paths Cove tried** lists what Cove tried. |
| **Needs a scanned video**                                                            | Cove has no video in this folder to look for in Whisparr. Add one video to it and scan the library, then select **Check again**.      |
| Cove could not read this path.                                                       | Whisparr did not answer. Check that it is running, then select **Check again**.                                                       |
| No longer a Cove library path                                                        | The folder is no longer a library path in Cove. Select **Remove this path**.                                                          |

_Whisparr does not have this folder's files at /videos._ means that nothing was stored. Whisparr can have only a
folder inside the library path. Then add that folder as a library path of its own in Cove, under **Settings →
Library → Paths & Storage**. It needs one scanned video.

### Which root folder an add uses

Cove chooses the folder. It adds a studio, performer or scene in the Whisparr root folder that holds
most of its files. One with no files goes to the first root folder that Whisparr can open and that Cove knows as
one of its library paths.

Cove adds nothing, and says why, in two cases:

- **Cove does not know where the folder is in Whisparr.** [Library paths](#library-paths) says what it needs: a
  path, a scanned video, or the folder's drive.
- **Whisparr has no root folder for the files.** Add one in Whisparr's **Settings → Media
  Management**.

## Pause downloads

Stop new downloads for a while, for example when a disk is almost full. This is for all of Whisparr, not only
for the scenes from Cove. Everything stays monitored.

1. Select **Pause downloads**, then confirm.

   ![The Pause downloads card says Downloads are on, with the button Pause downloads under it.](./img/pause-downloads.jpg)

2. To start them again, select **Resume downloads**, then confirm.

During a pause:

- Whisparr does not look for new releases and does not search automatically. In Whisparr's **Settings →
  Indexers**, Cove sets **RSS Sync Interval** to 0 and turns **Enable Automatic Search** off for each indexer.
- Downloads that had already started continue.
- **Search** in Cove searches nothing. It asks no question first, and says that downloads are paused. That
  search does not start later, so select **Search** again after you resume. A page that was already open when
  downloads were paused can still ask its usual question first.
- **Choose a release** searches and downloads nothing either.
- You can still monitor scenes, studios and performers. Their scenes wait until downloads resume.

A resume turns on only what the pause turned off. An indexer that was off before the pause stays off. For
every scene you monitor, Whisparr can then also download releases that came out during the pause.

| The card says                                                                                     | What it means                                                                                                                                                                                                                |
| ------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Downloads are on**                                                                              | Whisparr looks for new releases and searches automatically. If one of these is off in Whisparr's **Settings → Indexers**, the card says so.                                                                                  |
| **Whisparr has no indexers**                                                                      | Nothing can download until you add an indexer in Whisparr's **Settings → Indexers**.                                                                                                                                         |
| **Paused since** and a date                                                                       | Cove paused the downloads.                                                                                                                                                                                                   |
| **The pause is not complete**                                                                     | After the pause, something was turned on in Whisparr, or Whisparr did not take the whole change. **Search** in Cove still searches nothing. Select **Pause again** to turn it off, or **Resume downloads** to end the pause. |
| **Downloads are off in Whisparr**                                                                 | They were turned off in Whisparr, so Cove cannot turn them on. Use Whisparr's **Settings → Indexers**.                                                                                                                       |
| **Cove could not reach Whisparr**, **Whisparr refused the request**, **Cove could not read this** | Cove cannot tell if downloads are on or paused. If the setup at the top of the page says that the connection fails, [fix it](#connection) first. Then select **Try again**.                                                  |

If Prowlarr gives Whisparr its indexers, it turns automatic search on again about every 6 hours. To keep the
pause, open **Settings → Apps** in Prowlarr and set **Sync Level** to **Add and Remove Only** for Whisparr.

## Library sync

Library sync adds the scenes you have to Whisparr and links your files to them. It downloads nothing,
unless you also monitor the scenes.

1. Select **Count what would sync**. The card then shows how many of your scenes are **Not yet in
   Whisparr**, **Already in Whisparr** and **Skipped, no StashDB ID** (or ThePornDB).
2. Optional: turn on **Also monitor your scenes in Whisparr**. Whisparr can then download better files
   and delete the old ones, also your own, if the quality profile allows upgrades. It is off each time you open the page.
3. Select **Sync library to Whisparr**, then confirm.

![The Library sync card after a count, with the three figures and the monitor switch off.](./img/library-sync.jpg)

The sync shows how many scenes are done, and about how long is left once Cove can estimate it. A count of
more than 1,000 scenes also shows how far it is. You can leave the page. When the sync ends, its
[result](#what-the-sync-result-says) is under **Settings → Operations → Jobs**. The card shows it too, if
you stay on the page. For a sync that another account started, the card shows only that it runs, unless your
account may see all jobs.

A large library can take hours, and a first sync of several hundred thousand videos can take days. You
can keep using Cove. If you restart Cove, the sync stops. Start it again: it does not add a scene twice.

If many files were renamed or moved since the last sync, the sync tells Whisparr about all of them, and then
waits while Whisparr reads all its folders once. The job says so. While a folder with a linked file is not on disk, for
example because its drive is away, Whisparr reads one folder for each scene instead, and the sync takes much longer.
Connect the drive first. If the files are gone for good, run **Clean** under **Settings → Operations → Maintenance**.

- A skipped video has no ID from the metadata source Whisparr uses. See [Add an
  ID](./troubleshooting#add-an-id).
- A scene you excluded in Whisparr stays excluded. The count shows it under **Not yet in Whisparr**.
- A scene Whisparr excluded by itself because of its release date is added.
- _Nothing to add. The sync only checks for deleted or replaced files._ Every scene is in Whisparr with a
  file. You can still run the sync, for example when Whisparr was not running while you [deleted
  files](#when-you-delete-a-file-in-cove).
- _The last sync did not finish. Run it again._ Cove stopped or restarted during the sync, and the sync does
  not go on by itself. Count again and start it again. It adds nothing twice.
- After a first sync, run it again. See [Link the files a first sync
  missed](./troubleshooting#link-the-files-a-first-sync-missed).

### What the sync result says

The result counts the scenes, then the linked files, such as _120 scenes added, 30 already in Whisparr,
4 refused by Whisparr._ [What the figures in a result mean](#what-the-figures-in-a-result-mean) explains
each figure.

For _refused by Whisparr_ and _not confirmed by Whisparr_, open **Settings → System Info → Logs** in
Cove. Each line has the ID of the scene in the metadata source, the number in the address of its video
page in Cove, and what Whisparr answered. Cove leaves folders and names out of that answer. To see it in
full, look in Whisparr under **System → Log Files**. After a sync with very many such scenes, the log
names only the first ones. That page shows only the newest lines of the log. The older ones are in the
`logs` folder of Cove's data folder.

For _not added to Whisparr_, the sentences after the figures say why Whisparr cannot use the file. If the reason is
a library path without a root folder, add the root folder in Whisparr, then run the sync again. For the other
reasons, see [A job says some files were not linked](./troubleshooting#a-job-says-some-files-were-not-linked). To
keep those scenes out of Whisparr, do nothing.

A scene that you own is _not monitored_ in these cases, because Whisparr would download it again:

- Cove could not link its file.
- Whisparr has no file for it after the import.
- Whisparr still imports the file.

Run the sync again later, with **Also monitor your scenes in Whisparr** on.

### What the figures in a result mean

Every job reports with these figures. A figure that is zero is left out, except _files linked_ and, for a library
sync and **Sync my scenes**, _scenes added_.
After **Sync my scenes**, _files linked_ is left out too when the job gave Whisparr no new file. _Moved to another
folder_ is there only when the job added no scene and gave Whisparr no file.
If a sentence after the figures says that some files were not linked, see [A job says some files were not
linked](./troubleshooting#a-job-says-some-files-were-not-linked).

| Figure                                                                                    | What it counts                                                                                                                                                                                                                                                                                                                                        |
| ----------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| scenes added                                                                              | Scenes Whisparr did not have.                                                                                                                                                                                                                                                                                                                         |
| monitored, unmonitored, excluded, removed from the exclusion list                         | Scenes, studios or performers that Cove changed in Whisparr.                                                                                                                                                                                                                                                                                          |
| already in Whisparr, already monitored, already excluded and other figures with _already_ | Cove had nothing to change in Whisparr. A job that links files still links the files of these scenes.                                                                                                                                                                                                                                                 |
| not yet in Whisparr                                                                       | Only in a count: scenes a library sync would add.                                                                                                                                                                                                                                                                                                     |
| moved to another folder                                                                   | Scenes for which Whisparr now uses the folder that your file is in. After a library sync, they are also counted as _already in Whisparr_. None of your files move.                                                                                                                                                                                    |
| excluded in Whisparr, excluded                                                            | Scenes on Whisparr's exclusion list. They stay excluded.                                                                                                                                                                                                                                                                                              |
| not in Whisparr                                                                           | Whisparr does not have the scene, so there was nothing to change or to search.                                                                                                                                                                                                                                                                        |
| not monitored                                                                             | Scenes that Whisparr does not monitor. For a library sync, see [What the sync result says](#what-the-sync-result-says).                                                                                                                                                                                                                               |
| not set to new releases                                                                   | Studios or performers for which Cove could not fill in the tag names that **Monitor new releases** needs. The sentence after the figures says what to do.                                                                                                                                                                                             |
| refused by Whisparr                                                                       | Scenes or changes Whisparr did not accept. The reason is in Whisparr, under **System → Log Files**.                                                                                                                                                                                                                                                   |
| not confirmed by Whisparr                                                                 | Whisparr gave no clear answer. It can have made the change. After a library sync, run the sync again. After a search for better files, it can also mean that nothing was searched, so search again. A change that you replaced with a newer one during the job counts too.                                                                            |
| not added to Whisparr                                                                     | Scenes whose files Whisparr cannot use. The sentences after the figures say why.                                                                                                                                                                                                                                                                      |
| skipped                                                                                   | Cove sent nothing. For an action on a selection, for new videos and for **Sync my scenes**, the reason is in parentheses, such as _not in Whisparr_, _excluded_, _not monitored_, _movie_, _downloads are paused_ or _no StashDB ID_.                                                                                                                 |
| movie, movies                                                                             | [Feature movies](./index.mdx#feature-movies-and-jav). Cove does not send an action on a scene for a movie.                                                                                                                                                                                                                                            |
| with no StashDB ID, with more than one StashDB ID                                         | Videos without one clear ID from the metadata source Whisparr uses. See [Add an ID](./troubleshooting#add-an-id).                                                                                                                                                                                                                                     |
| with no access for your Cove account                                                      | Scenes your Cove account may not see.                                                                                                                                                                                                                                                                                                                 |
| already at the wanted quality                                                             | Whisparr's file has the quality at which the profile stops, or a better one. You need to do nothing.                                                                                                                                                                                                                                                  |
| in Whisparr without a file                                                                | Whisparr has the scene but no file for it. If you have the file in Cove, [link it](./how-to/link-your-files#link-the-file-of-one-scene). If not, select **Search** on the scene.                                                                                                                                                                      |
| with a quality profile that allows no upgrades                                            | Whisparr would take no better file. [Choose another profile](./how-to/control-scenes#change-the-quality-profile-of-a-scene) for the scene, or allow upgrades in this profile in Whisparr.                                                                                                                                                             |
| without a connection to Whisparr                                                          | The connection was removed while the job ran. Connect Whisparr again.                                                                                                                                                                                                                                                                                 |
| files linked                                                                              | Files that Whisparr has, or that it accepted in this job. It imports them after that. After **Sync my scenes**, only the files that this job gave to Whisparr.                                                                                                                                                                                        |
| not imported                                                                              | Files Whisparr did not take. The reason is in Whisparr, under **System → Log Files**.                                                                                                                                                                                                                                                                 |
| old scene, old scenes                                                                     | Scenes that a video had before you [changed its ID](./how-to/link-your-files#change-the-id-of-a-video). Whisparr can still have the file for them. The next Cove scan or library sync tries again.                                                                                                                                                    |
| performers now shown in Whisparr                                                          | Performers Cove made visible in Whisparr. See [Performers shown in Whisparr](#performers-shown-in-whisparr).                                                                                                                                                                                                                                          |
| scenes or movies unmonitored or excluded _because …_                                      | Scenes and feature movies Cove changed in Whisparr because you [deleted their files](#when-you-delete-a-file-in-cove). Also scenes because you [changed the ID of their videos](./how-to/link-your-files#change-the-id-of-a-video), and both because you [moved a file where Whisparr cannot use it](./how-to/link-your-files#move-or-rename-a-file). |
| scenes or movies Whisparr did not change                                                  | Scenes and feature movies whose files you deleted, but Whisparr did not answer or refused the change. A later job tries again.                                                                                                                                                                                                                        |

## What Whisparr Sync connects to

- **Whisparr**, with the API key you enter. Cove stores the key and never sends it to your browser.
- **The metadata source Whisparr uses**, StashDB or ThePornDB, with the key Cove already has for it.
  Cove reads scene counts, names, details and covers there. Your browser loads the covers from that
  source: on the **Missing** tab, in **Choose a release**, and in the list of downloads that wait for you.
  Whisparr Sync names itself in each request it sends there.
- **Whisparr calls Cove** when it imports a file. Cove refuses a call without the secret that it
  gave Whisparr.

## Who can open and change these settings

Cove's owner account can do everything here. Any other account needs these permissions in its role:

| To do this                                                                                                                                            | The role needs                                                                                                |
| ----------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------- |
| See Whisparr Sync anywhere in Cove.                                                                                                                   | Permission to view extensions (`extensions.read`).                                                            |
| Open this page.                                                                                                                                       | Permission to change application settings (`system.settings.write`).                                          |
| Read what Whisparr has, on this page, in the widget, and in the rest of Cove.                                                                         | The **Videos** view permission (`videos.read`).                                                               |
| Read Whisparr's own messages, and _Whisparr's reason_ for a download that failed.                                                                     | The **Files** view permission (`files.read`).                                                                 |
| See the folder paths in the setup checks.                                                                                                             | Permission to configure extensions (`extensions.configure`).                                                  |
| Save this page, and use its buttons.                                                                                                                  | Permission to configure extensions (`extensions.configure`).                                                  |
| See how many videos have a link in question, when Cove [finds a better scene](./how-to/control-scenes#when-cove-finds-a-better-scene).                | The **Videos** edit permission (`videos.write`).                                                              |
| Add, monitor or search for scenes, studios and performers, choose a release yourself and read why Whisparr refuses it, exclude scenes, or link files. | Permission to use Whisparr Sync (`com.alextomas955.whisparrsync.use`).                                        |
| [Import](./troubleshooting#import-a-download-that-waits-for-you) or [reject](./troubleshooting#reject-a-download) a download that waits for you.      | Permission to change application settings, to configure extensions, to view videos, and to use Whisparr Sync. |
| See the files that Cove did not import, or [try one again](./troubleshooting#try-a-file-again).                                                       | Permission to change application settings, and to configure extensions.                                       |
| [Remove a download](./how-to/control-scenes#remove-a-download) of a scene, or delete the files of one you reject, because this deletes files.         | Permission to use Whisparr Sync, and the **Files** delete permission (`files.delete`).                        |

The result of an action can name a library path, and the path of the same folder in Whisparr. An account
that cannot see the folder paths in the setup checks can read them there.

No default Viewer or Member role has `system.settings.write`, `extensions.configure`, `files.delete` or
`com.alextomas955.whisparrsync.use`. Cove gives the Admin role the
permission to use Whisparr Sync. An Admin role that Cove 1.9.0 made can lack the others. Use the owner
account for them, or a role of your own.

Cove adds the permission to use Whisparr Sync when it starts. After you install Whisparr Sync, restart
Cove once. Cove's built-in roles cannot be edited. In **Settings → Security & Access → Roles**, select **New
role**, or edit a role you made, and select the permission under **Whisparr Sync**. Then give that role to
the account, beside the role it already has. The owner account can use Whisparr Sync without the restart.

## Uninstall Whisparr Sync

Cove keeps an extension's data when you uninstall it. If downloads are
[paused](#pause-downloads), select **Resume downloads** first, because Whisparr stays paused without Whisparr
Sync. To also remove the API key and the webhook:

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
- What Whisparr has. It goes on using your files where they are, so a delete or an upgrade in Whisparr still
  deletes them.
- Whisparr's rename settings, as Cove left them. Turn them on in Whisparr's **Settings → Media
  Management** if you want them.
