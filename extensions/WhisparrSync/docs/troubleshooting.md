---
id: troubleshooting
title: Troubleshooting
sidebar_position: 4
description: What to do when a Whisparr Sync message does not say enough, or when something does not work and there is no message.
---

If you saw a message, search this page for its first words. If the message tells you what to do, do that.
This page has the messages that need more. With no message, start at [Something is wrong and there is no
message](#something-is-wrong-and-there-is-no-message).

The messages here name StashDB. If Whisparr uses ThePornDB, yours name ThePornDB. Messages about a
performer say "this performer" where these say "this studio".

## Something is wrong and there is no message

### You cannot find a Whisparr tab or icon

- **The Whisparr tab of a video.** Open the video. In the column of icons at the left, select the puzzle
  piece. Move the pointer over an icon to read its name. [Control one
  scene](./how-to/control-scenes#control-one-scene) shows it.
- **The Missing tab.** It is the last tab under the details of a studio or performer.
- **The round Whisparr icon.** On a studio or performer page, it is directly left of **Edit**. On the
  **Videos**, **Studios** and **Performers** pages, it is directly left of **+ New**.

If they are not there:

1. Go to **Settings → Extensions → Installed Extensions**. The button beside Whisparr Sync must say
   **Enabled**. **Settings** is the gear icon at the top right of Cove.
2. Reload the page.
3. Ask an administrator if your role has the permissions `extensions.read` and
   `com.alextomas955.whisparrsync.use`. Cove offers the second one after its first restart with Whisparr
   Sync installed.

### A search finds nothing

_Whisparr is searching for this scene._ means only that the search started. If the badge does not
change after a few minutes, select **Refresh** on the **Missing** tab. If it still does not change, look
in Whisparr:

1. **Settings → Indexers** has at least one indexer, a site that Whisparr searches.
2. **Settings → Download Clients** has a download client, the program that downloads.
3. **Activity → Queue** shows the download, if Whisparr found one.

If all this is correct, no indexer offers the scene now, or the search does not fit the names on the site.
Try a newer scene to test the search. When you select several videos, **Search** acts only on the
monitored ones. **Search for better files** acts only on scenes that have a file in Whisparr below the
quality at which their profile stops, and only if the profile allows upgrades.

By default, Whisparr searches only by studio and date. A site that names its releases by title may then
return nothing. To search by title too:

1. In Cove, go to **Settings → Extensions → Whisparr Sync**.
2. On **Title search**, select **Search by title too**. Cove turns on **Search Title Only** in Whisparr.

Whisparr then sends one more search to each indexer for every scene. Its other searches do not change.
If **Title search** is among the checks that passed, Whisparr searches by title already.

If the releases of a studio have another studio name than Whisparr, [give Whisparr that
name](./how-to/monitor-studio-or-performer#search-with-another-studio-name).

### A scene you have shows as missing {#videos-with-no-id}

Cove finds the scenes you have by the ID on each video. A video with no ID can show on the **Missing**
tab as a scene you do not have, and Whisparr can then download it again. A line above the cards counts
these videos, such as _40 of your 153 videos have no StashDB ID._

1. On that line, select **Show these videos**. The **Videos** tab opens with only those videos.
2. Move the pointer over a card and select the checkbox in its top left corner. Do the same for the
   other videos.
3. In the bar above the cards, select **Research**. Under **Sources**, select the one Whisparr uses,
   StashDB or ThePornDB, then select **Research** at the bottom of the dialog.
4. When the job is finished, go back to the **Missing** tab and select **Refresh**.

Research matches a video by its file fingerprint and adds the ID when it is sure enough. If it finds few
matches, go to **Settings → Operations → Scan & Generate** and generate **Perceptual hashes (phash)**,
then select **Research** again. For a video it still does not match, use the
[Tagger](#add-ids-with-the-tagger) or [add the ID](#add-an-id) yourself.

### Cove asks you to sign in after you connect {#connecting-signs-you-out}

When Whisparr calls Cove at some addresses, such as `host.docker.internal`, Cove turns its sign-in on
and refuses the call. The page warns you before you connect: _Connecting Whisparr to Cove can turn on
Cove's sign-in. Cove then asks you to sign in, or to set a password if you have none._

1. Sign in with your Cove owner account. If it has no password yet, Cove shows **Owner setup**: enter a
   username and a password, then select **Set owner sign-in**.
2. Select **Connect Whisparr to Cove** again.

An IP address on your network, such as `192.168.1.10`, or a container name does not turn sign-in on.

### A download does not appear in Cove

Check these in order:

1. On the Whisparr Sync page, the **Import webhook** check passes. If not, select **Connect Whisparr to
   Cove**.
2. Whisparr has finished. If the Whisparr Sync page says that a download needs a decision, [import it
   there](#import-a-download-that-waits-for-you). If the video's **Whisparr** tab, or the card on the
   **Missing** tab, says **Waiting to import**, look in Whisparr, under **Activity → Queue**.
3. The Whisparr Sync page has no card **Cove did not import these files from Whisparr**. If it has, see
   [Files that did not reach your library](#files-that-did-not-reach-your-library).
4. The page does not say _No import yet._ If it does, and Whisparr has imported a file since you
   connected it, the webhook address can be wrong. Under **Connection**, select **Change** beside
   **Import webhook**, check the address and select **Try this address**.

Every 15 minutes, Cove also imports the files that the webhook missed. It does not import:

- what Whisparr imported more than 5 minutes before you connected it
- a video that you deleted, unless Whisparr downloads it again

### The old file stays after an upgrade

When Whisparr replaces a file that Cove linked, the old file stays in your library folder. Neither
Whisparr nor Cove deletes it. If both files would have the same name, the new one has a code in
brackets, such as `Scene (38-100).mp4`. What to do depends on [When Whisparr replaces a
file](./settings#when-whisparr-replaces-a-file).

With **Keep both files**:

1. Open the video, then its **File Info** tab in the column of icons at the left.
2. On the new file, select **Set as primary**, then select **Set as primary** in the dialog. If the
   scene has segments or clips and the files do not have the same timeline, the dialog shows **Use
   automated matching** and **Remove all timed content** instead. Select one and follow the steps.
3. On the old file, select **Delete video file**.
4. Select **Delete from disk**. Only an account that may delete video files sees this button.

With **Keep only the new file**:

1. Delete the old file from your library folder yourself.
2. In Cove, go to **Settings → Operations → Maintenance**. Beside **Clean**, select **Run**. Clean
   removes Cove's record of the old file.

Delete the file first. If you do not, a later scan can add it again as a separate video.

### Whisparr shows the wrong quality for a linked file

**Analyze video files** is off in Whisparr's **Settings → Media Management**. Whisparr then shows a low
quality, such as WEBDL-480p, and can download the scene again. Turn the setting on before you link
files. For a file that is already linked, change its quality on the scene's page in Whisparr.

### Whisparr shows the old file of a video you converted

Whisparr keeps the details of the old file until Cove links the converted one. If Whisparr looks in the
scene's folder after the old hard link is gone, it can say that the scene has no file, and then download a
monitored scene again.

1. Run a Cove scan.
2. Run a [library sync](./settings#library-sync).

Whisparr shows the new size and quality after it scans the scene's folder the next time.

Until Whisparr records the new file, Cove keeps the old hard link and counts it as **waiting for a later
job**. It can also keep the link when the old file is less than an hour old. Run the sync again after an
hour.

If the link still waits after that, Whisparr probably did not take the new file. This can be so also when the
result says **1 imported by Whisparr**, because Whisparr accepts a file before it imports it. The result gives
the cause of [some failures](#a-job-says-some-files-were-not-linked). For the others, look for the reason in
Whisparr, under **System → Log Files**. Fix the cause, then run the sync again.

If the scene has a second file that Whisparr already records, Whisparr keeps that file, and the result says **0
imported by Whisparr**.

If Whisparr downloaded or renamed the old file itself, a library sync does not replace it. The old file
stays in `.wsync` and takes space. To replace it:

1. In Whisparr, unmonitor the scene, so that Whisparr does not download it again.
2. Delete the scene's file in Whisparr. The converted file in your library stays.
3. Run a library sync.
4. Monitor the scene again if you want upgrades.

[Convert a video you linked](./how-to/link-your-files#convert-a-video-you-linked) has the steps for the next
video.

### Whisparr cannot import an upgrade of a linked file

Whisparr's queue says _Access to the path … is denied_ and names a folder in `.wsync`. Cove and
Whisparr run as different users, and Whisparr's user cannot write in that folder.

Give both users a group that can write in the library path, and set the folders so that new ones keep
that group. On Linux:

```bash
chgrp -R media /path/to/library
chmod -R g+rwX /path/to/library
find /path/to/library -type d -exec chmod g+s {} +
```

Replace `media` with your group. Whisparr imports the download the next time it checks its queue.

### Whisparr does not replace a file with a better one

The scene's quality profile does not allow upgrades, or the file already has the quality shown as
**Upgrades until** on the video's **Whisparr** tab. [Choose another
profile](./how-to/control-scenes#change-the-quality-profile-of-a-scene) for the scene, or change the
profile itself in Whisparr, under **Settings → Profiles**.

### Older scenes do not appear

Whisparr puts older scenes on its exclusion list when a studio or performer has a start date and Whisparr
has no tag name for this. **Monitor new releases** in Cove fills in the name first. Scenes that were
already on the list stay there, also when you change to **Monitor all scenes**. To get them:

1. In Whisparr, go to **Settings → General**. Check that **Exclude Studio's after date Scenes Tag** and
   **Exclude Performer's after date Scenes Tag** have a name, such as `start-date`.
2. Go to **Settings → Import Lists → Import List Exclusions** and remove the scenes.
3. Open the studio or performer in Whisparr and select **Refresh & Scan**.
4. In Cove, on the **Missing** tab, select **Refresh**.

### Cove could not fill in the tag names

**Monitor new releases** needs two tag names, and Whisparr did not take them. Nothing was monitored. Enter
the names yourself in Whisparr, under **Settings → General**, and save. If Whisparr shows an error when you save,
correct that setting first. Then select **Monitor new releases** again.

### Unmonitor did not stop a download

**Unmonitor** on a studio or performer stops new scenes only. A scene that is already monitored can
still download. To stop those too, open the **Missing** tab and select **Unmonitor all listed**. See
[Turn monitoring off](./how-to/monitor-studio-or-performer#turn-monitoring-off).

### A download is not removed

After you [remove a download](./how-to/control-scenes#remove-a-download), a line can say that it is not removed:

- **The download goes on, because Whisparr could not remove it.** Whisparr did not reach your download client, or
  the client refused. Check **Settings → Download Clients** in Whisparr, then remove the download again.
- **Cove could not confirm that the download was removed.** Whisparr did not answer in time, or the
  download ended before Whisparr could remove it. Look in Whisparr, under **Activity → Queue**. If the
  download is still there, remove it there.
- **Cove could not finish the change.** Cove did not get an answer from Whisparr. Check that Whisparr is running,
  then remove the download again.
- **Nothing was changed. Your Cove account cannot remove downloads.** Your account lost the **Files** delete
  permission after you opened the page. See [who can use it](./settings#who-can-open-and-change-these-settings).

You cannot remove a download that Whisparr shows as finished. Remove it in Whisparr, under **Activity → Queue**. If
it waits for you to import it, [reject it](#reject-a-download) instead.

If you see a download that still runs, but no **Remove download** and no **x**, your Cove account does not have the **Files** delete
permission. See [who can use it](./settings#who-can-open-and-change-these-settings).

### A file did not go to its new scene

After you [change the ID of a video](./how-to/link-your-files#change-the-id-of-a-video), a job gives its file to the
new scene in Whisparr. The result of the job is under **Settings → Operations → Jobs**.

- **Cove could not read the file.** Its drive can be away, or you renamed the file outside Cove. Connect the drive,
  then run a Cove scan. The new scene gets the file once the scan finds it.
  Until then, the old scene can keep its hard link, and Cove unmonitors it again if you monitor it. If the new
  scene is monitored, Whisparr can also download it.
- **Whisparr was off, or a setup check failed.** Cove does the work once Whisparr answers and the checks pass.
- **The video has no ID, or two IDs from the same source.** Nothing changes in Whisparr until the video has one ID.
- **Another video has the old scene.** The old scene stays monitored and gets the file of that video. The next
  [library sync](./settings#library-sync) removes the old hard link.
- **You changed the ID more than once.** Only the scene with the newest ID gets the file. A scene in between is
  unmonitored too, if a job had already ended for it. If not, it stays as it is in Whisparr, so one that is monitored
  can still download.

When you merge the video into one with the other ID, and the kept video has only that ID, the result depends on what
you choose for the files:

- **Attach the files to the kept video**, or **Merge into one video and keep every file** in the Duplicate Finder.
  If Whisparr downloaded the file, it goes to the scene with the other ID, and the old scene is unmonitored. If Cove
  only linked the file, the old scene stays monitored and keeps its hard link. Unmonitor that scene in Whisparr, and
  delete its file there. This deletes the hard link, not your own file.
- **Remove the files of the merged video.** The Duplicate Finder does this unless you choose otherwise. It counts as
  [deleting the merged video](./settings#when-you-delete-a-file-in-cove). If you also delete the file from disk, your
  setting decides what happens to the old scene. If the file stays on disk, Whisparr is told nothing. The old scene
  then stays monitored and keeps the file.

### A movie has no studio or performers

They come a while after the file, when Cove next reads Whisparr's history. Cove adds only those that you
already have with the same ID, and creates none.

1. Add the [ID](#add-an-id) to the studio or performer. Use the one from the source that Whisparr reads scenes
   from.
2. If the movie arrived before that, add the studio and performers to its video yourself.

Do not add the ID of a scene to the video of a movie. The movie is not that scene. Cove goes on treating the
video as a movie, so it does not add that scene to Whisparr or link the file. The scene stays on the **Missing**
tab, and a download of it becomes a video of its own. The same applies when you merge the video of a movie with
the video of a scene: the video that you keep is then the movie.

### A deleted file still takes space

Cove keeps a [hard link](./how-to/link-your-files#what-changes-on-disk) for each linked file. After you
delete a video, the job **Clean up after deleted files** removes the link and frees the space. The link
stays for longer when:

- **You deleted the file outside Cove.** In Cove, go to **Settings → Operations → Maintenance**. Beside
  **Clean**, select **Run**.
- **The file is less than an hour old, Whisparr was not running, or Cove could not remove the link.** The
  next deleted video, Cove scan or library sync tries again.
- **Another video has the same scene, or you moved the file to another drive.** A library sync removes the
  link after it linked the other file. If that file is in another library path, Whisparr must also have
  the scene in its new folder. If the sync says that some files were not linked or some scenes were not
  added, correct that first.
- **The video is still in Cove, without a file.** Cove keeps the link, because Whisparr downloads a
  monitored scene that lost its file. Delete the video too.
- **Whisparr downloaded the file into `.wsync` itself.** Delete the file in Whisparr too.
- **The torrent client still has the file.** It keeps a hard link of its own while it seeds. Remove the
  torrent with its files, then run a library sync.
- **The file was linked for two scenes.** This is so when the video had two StashDB IDs. Cove cannot tell
  the second hard link from a file in your library, so it keeps both. It tells Whisparr only about the
  scene that it imported the file for. In Whisparr, unmonitor each of the two scenes and delete its file.

To run a library sync, go to **Library sync** at the bottom of the Whisparr Sync page. Select **Count what
would sync**, then **Sync library to Whisparr**. You can do this also when the card says that there is
nothing to add. If no video in your library has an ID, the button is not available. Run a Cove scan
instead.

### Whisparr downloads a scene you deleted

Whisparr downloads a monitored scene that has no file. Cove unmonitors a scene after you delete its last
file, unless [When you delete a file in Cove](./settings#when-you-delete-a-file-in-cove) is **Leave it
monitored**. Whisparr can still download it when:

- **You selected Monitor all scenes afterwards.** That monitors the scene again. Choose **Exclude it** to
  keep deleted scenes out.
- **You deleted the file outside Cove, and ran a library sync before Clean.** Run **Clean** first.
- **You deleted the file together with its folder, outside Cove, or Cove could not look for the file.** See
  [When you delete a file in Cove](./settings#when-you-delete-a-file-in-cove).
- **Cove neither linked the file nor imported it from Whisparr.** Cove cannot tell which scene it was for.
  Unmonitor or exclude the scene before you delete it.

### Renamer does not rename a download

Cove links a download before Renamer renames it. If Cove cannot link it, Renamer does not rename it.

1. On the Whisparr Sync page, correct each setup check that fails. Cove then links the waiting downloads.
2. Under **Settings → Operations → Jobs**, read the result of **[Whisparr Sync] Link new downloads**.
3. If the file is still not linked, open its studio's page, select the round Whisparr icon, then **Link
   my files**.

Do this before you rename the file or change the video's details. If the file is moved to another folder
first, Whisparr loses it and can download it again.

## Messages on any page

| Message                                                                              | What to do                                                                                                                                                                                                                                                                                                                                                                |
| ------------------------------------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Cove could not reach Whisparr. Check that Whisparr is running.**                   | Start Whisparr, wait 10 seconds, then select **Try again** or **Refresh**. After an action: start Whisparr, then reload the page. Unless the message starts with _Nothing was changed._, Whisparr can have made the change already.                                                                                                                                       |
| **Whisparr refused the API key. …**                                                  | Copy the key again, into **Connection** on the Whisparr Sync page. The address is correct.                                                                                                                                                                                                                                                                                |
| **Whisparr is too old for Whisparr Sync. Update Whisparr to the latest version.**    | See [Whisparr is too old](#whisparr-is-too-old).                                                                                                                                                                                                                                                                                                                          |
| **Whisparr Sync setup is not finished. The \<check\> check failed. …**               | Fix the check it names. See [A setup check fails](#a-setup-check-fails).                                                                                                                                                                                                                                                                                                  |
| **Your Cove account cannot …**                                                       | Ask an administrator to add the permission that the message names to your role, then reload the page. The Videos view permission is `videos.read`. The permission to configure extensions is `extensions.configure`. The permission to use Whisparr Sync is `com.alextomas955.whisparrsync.use`, and Cove offers it after its first restart with Whisparr Sync installed. |
| **Cove could not confirm that the job started. Check Settings → Operations → Jobs.** | Look there before you select the button again, because the job can be running. **Settings** is the gear icon at the top right of Cove.                                                                                                                                                                                                                                    |
| **Cove could not read which metadata source Whisparr uses.**                         | Open Whisparr and finish its first-time setup, which asks for the source.                                                                                                                                                                                                                                                                                                 |
| **Whisparr's answer is too large for Cove to read.**                                 | Make the change in Whisparr.                                                                                                                                                                                                                                                                                                                                              |

### Cove could not count the scenes

The confirmation of **Monitor all scenes** says _Cove could not count them._ or, for a selection, _Cove could
not count the other 2._ You can still confirm. The usual reasons:

- The studio or performer has no ID from the source Whisparr uses, or more than one. Cove cannot monitor it
  in Whisparr either. [Correct the ID](#a-studio-performer-or-video-has-no-id-or-the-wrong-one) first.
- StashDB or ThePornDB did not answer in time, or Cove has no working metadata server for it. Check
  **Settings → Data Sources & Data → Metadata Servers**.
- You selected more than five studios or performers, and Whisparr uses ThePornDB. Cove does not count so
  many there.

### A studio, performer or video has no ID, or the wrong one

Whisparr finds a studio, performer or scene by its ID from one metadata source, StashDB or ThePornDB.
An ID from the other source does not count. A card in this state has the badge **No usable ID**. Move
the pointer over it to see which source the ID must come from.

- **No ID.** [Add the ID](#add-an-id) from the source Whisparr uses.
- **More than one ID.** Remove the wrong ones, in the same place.
- **A wrong ID.** For a download, Cove can [find the right scene, for
  you to accept](./how-to/control-scenes#when-cove-finds-a-better-scene). Otherwise, correct it in the same place, then select
  **Refresh** on the **Missing** tab. The file of a video [goes to the right scene by
  itself](./how-to/link-your-files#change-the-id-of-a-video).

### Add an ID

These steps are for StashDB. If Whisparr uses ThePornDB, use the [Tagger](#add-ids-with-the-tagger), which
adds the ID for you.

1. Open the scene on StashDB. Its ID is the last part of the page's address:
   `https://stashdb.org/scenes/<ID>`. Copy it.
2. In Cove, open the video. In the column of icons at the left, select the pencil, **Edit**.
3. Go down to **Remote IDs**. In the list, select StashDB. In **Remote ID**, paste the ID.
   If there is no empty row, select **+ Add remote ID** first.
4. Select **Save**.

   ![On a video page, the pencil opens the Edit tab. At its end, a server and an ID are entered under Remote IDs.](./img/add-remote-id.webp)

For a studio or performer, select **Edit** at the top right of its page. **Remote IDs** is in the dialog.

### Add IDs with the Tagger

The Tagger finds the scene for you, for one video or for many.

1. Open the **Videos** page and select **Tagger**, the tag icon in the toolbar.
2. In **Source**, select the one Whisparr uses, StashDB or ThePornDB.
3. Select **Search all**. The scenes it finds show below each video.
4. Compare the title, the cover and the length. When the scene is the right one, select **Apply _N_
   changes** below it.

The **Studios** and **Performers** pages have a Tagger too.

## The Whisparr Sync page

### Test connection fails

| Message                                                  | What to do                                                                                                                            |
| -------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------- |
| **Cove could not reach Whisparr at \<address\>. …**      | In Docker, do not use `localhost`. Enter Whisparr's container name and port, such as `http://whisparr:6969`.                          |
| **\<address\> is not the Whisparr API. …**               | Something else answers there. Cove does not follow an address that sends it on to another server or port, so enter the final address. |
| **That address is Whisparr \<version\>. …**              | Whisparr Sync works with Whisparr v5 only. Use its latest version.                                                                    |
| **Whisparr \<version\> is too old for Whisparr Sync. …** | Update Whisparr to the latest version. See [Whisparr is too old](#whisparr-is-too-old).                                               |

### Whisparr is too old

Whisparr Sync works only with the latest versions of Whisparr v5. With an older one, Whisparr Sync is off: its
pages say that Whisparr is too old, and Cove imports nothing and changes nothing in Whisparr.

1. Update Whisparr to the latest version. In Docker, pull the image again and recreate the
   container.
2. On the settings page, select **Test connection**.

Within 15 minutes, Cove imports what Whisparr downloaded in the meantime. If you had
[paused downloads](./settings#pause-downloads), they stay paused. You can resume them after the update.

### A setup check fails

The setup steps at the top of the Whisparr Sync page list each check that fails. After you change
something in Whisparr, select **Check again**.

| Check                    | What to do                                                                                                                                                                                                                                                                                                                                  |
| ------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Whisparr connection**  | In the first setup step, correct the address or the key, then select **Save changes**. See [Test connection fails](#test-connection-fails).                                                                                                                                                                                                 |
| **Metadata source**      | Finish Whisparr's first-time setup, which asks for the source.                                                                                                                                                                                                                                                                              |
| **Cove metadata server** | This check only warns, but Cove imports nothing from Whisparr until it passes. In Cove, go to **Settings → Data Sources & Data → Metadata Servers** and add the server with its API key. Cove then imports the waiting files within 15 minutes.                                                                                             |
| **Root folder**          | See [The Root folder check fails](#the-root-folder-check-fails).                                                                                                                                                                                                                                                                            |
| **File renaming**        | Select **Turn it off** on the check. If Whisparr refuses, go to its **Settings → Media Management** and select **Show Advanced**. In **File Management**, turn **Automatically Rename Folders and Files** off, then save. If the check only warns, see [File renaming warns while Renamer is on](#file-renaming-warns-while-renamer-is-on). |
| **Hard links**           | Select **Turn it on** on the check. If Whisparr refuses, go to its **Settings → Media Management**. In **Importing**, turn **Use Hardlinks instead of Copy** on, then save.                                                                                                                                                                 |
| **Library write access** | See [The library write access check fails](#the-library-write-access-check-fails).                                                                                                                                                                                                                                                          |
| **Import webhook**       | The webhook is how Whisparr tells Cove that a download is finished. In the second setup step, select **Connect Whisparr to Cove**.                                                                                                                                                                                                          |
| **Monitor New Items**    | This check only warns. In Whisparr, go to **Settings → General** and turn **Monitor New Items** on, then save. With it off, Whisparr does not download the new scenes of a studio or performer you monitor.                                                                                                                                 |
| **Title search**         | This check only warns, and it matters only if your searches find nothing. Select **Search by title too** on the check. If Whisparr refuses, go to its **Settings → Indexers** and select **Show Advanced**. Turn **Search Title Only** on, then save.                                                                                       |

When Cove cannot read a Whisparr setting, the check says so. Check that Whisparr is running.

### The Root folder check fails

Each Whisparr root folder must be one of Cove's library paths, or a folder inside one.

| Message                                                                                  | What to do                                                                                                                                                         |
| ---------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Add a root folder in Whisparr's Settings → Media Management.**                         | Whisparr has none. Add the folder that holds your videos, at the path Whisparr has for it.                                                                         |
| **Cove does not know which of its library paths this is. Enter the missing path below.** | Under **Library paths that need a path in Whisparr**, enter the path in **Path in Whisparr**, then select **Save**. See [Library paths](./settings#library-paths). |
| **Cove needs one scanned video to find this folder. See Library paths below.**           | Add one video to the folder. In Cove, scan the library under **Settings → Operations → Scan & Generate**. Then select **Check again**.                             |

### File renaming warns while Renamer is on

Whisparr's **Rename Movies** or **Rename Scenes** is still on, and Cove could not turn it off. This
blocks nothing, but new downloads arrive under Whisparr's name.

1. Select **Check again**. Cove tries the change again.
2. If the warning stays, in Whisparr go to **Settings → Media Management**. In **Movie Naming**, turn
   **Rename Movies** and **Rename Scenes** off, then save.
3. If Whisparr does not save, it marks a naming format that it no longer accepts. Correct that format,
   then save again.

### The library write access check fails

The check names the library path.

- **Cove cannot write in the folder.** Give the user that Cove runs as write access to it. If Cove runs
  in Docker, see [Give Cove's container write access](#give-coves-container-write-access).
- **The drive is not mounted.** Cove makes nothing in a library path that is missing or empty. Mount the
  drive, then select **Check again**.
- **The drive does not allow hard links.** Move the library to a drive that does. Drives formatted as
  FAT32 or exFAT do not, and some network shares do not.
- **Cove cannot recognize its hard link.** See [Use a drive where Cove recognizes its hard
  links](#use-a-drive-where-cove-recognizes-its-hard-links).

#### Give Cove's container write access

Cove's Docker image runs as user and group `1655`, and does not read `PUID` or `PGID`. Run it as the
user that owns your library, which is normally the user Whisparr runs as:

1. In Cove's container settings, make sure the library mount does not end in `:ro`, which makes it
   read-only.
2. Find the user and group that own the library: run `ls -ln` on the folder that holds it. The third
   and fourth columns are the two numbers.
3. Stop Cove, then make those numbers the owner of the folders you mount at `/config`, `/generated`,
   `/cache` and `/backups`. For example: `sudo chown -R 1000:1000 ./cove/config`.
4. In Cove's service in the compose file, add the same numbers: `user: "1000:1000"`.
5. Start Cove, then select **Check again**.

#### Use a drive where Cove recognizes its hard links

A drive normally reports a file and its hard link as one file. Some folders that join several drives report
them as two. Cove would then take its own links for new downloads, so it links nothing there.

- **mergerfs.** Update it, or add `use_ino` to its mount options. If the options set `inodecalc` to
  `path-hash`, remove that. Mount it again and restart both containers, then select **Check again**.
- **Unraid.** User shares, the paths under `/mnt/user`, can do this. If all files of the share are on one
  pool, [give the share exclusive access](#give-an-unraid-share-exclusive-access). If not, [use a library
  path for each drive](#use-a-library-path-for-each-unraid-drive).

#### Give an Unraid share exclusive access

The paths in both containers stay as they are.

1. In Unraid's **Settings → Global Share Settings**, set **Permit exclusive shares** to **Yes**.
2. In the share's settings, set **Primary storage** to the pool and **Secondary storage** to **None**.
3. Check that the share shows **Exclusive access: Yes**. It does not while a file of the share is on
   another drive.
4. In both containers, check that the host path is the share or a folder in it, not `/mnt/user` itself.
   Then restart both containers.
5. Select **Check again**.

#### Use a library path for each Unraid drive

The path of a disk or pool shows only the files on that drive. **Clean** deletes a video from Cove when
its file is not at the path Cove knows, so do not run **Clean** before step 7.

1. In the share's settings in Unraid, set **Secondary storage** to **None**. The mover then leaves the
   files on the drive they are on. If it moved one later, Cove could no longer find it at its path.
2. In both containers, replace the user share with every disk and pool that has files of your library.
   Give each a new container path, such as `/media1` for `/mnt/disk1/media` and `/media-cache` for
   `/mnt/cache/media`.
3. If Whisparr's download folder is under `/mnt/user`, change its host path to the disk or pool that holds
   it. Unraid warns that you can lose files when a program moves them between a user share and a disk path.
4. In Cove, add each new container path under **Settings → Library → Paths & Storage**. In Whisparr, add
   each as a root folder under **Settings → Media Management**. Keep the old path in both for now.
5. In Cove, scan the library under **Settings → Operations → Scan & Generate**. Cove finds the files at
   their new paths and keeps their videos.
6. When the scan has ended, open a video from each drive and check that it plays. Then remove the old path
   in Cove and in Whisparr, and select **Check again**.
7. Run a [library sync](./settings#library-sync), so that Whisparr gets the new paths too. You can now use
   **Clean** again.

### Whisparr cannot reach Cove

The page says _Whisparr could not reach Cove at these addresses:_ and lists each address with the
reason:

| Reason                                                   | What it means                                                                                               |
| -------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------- |
| the connection was refused                               | Nothing answers on that port at that address. From inside a container, `localhost` is the container itself. |
| no answer                                                | The address is on a network Whisparr cannot reach, or a firewall blocks the call.                           |
| not a full address with http:// or https:// at the start | Enter the full address, such as `http://192.168.1.10:5073`.                                                 |
| Whisparr gave no reason                                  | Look in Whisparr's **System → Log Files**.                                                                  |
| Other words                                              | Whisparr's own answer, such as an HTTP error from something other than Cove at that address.                |

To give Whisparr an address yourself:

1. Find the address of the computer Cove runs on, such as `192.168.1.10`. If Cove and Whisparr run in
   containers on the same Docker network, you can use Cove's container name, such as `cove`.
2. In **Address Whisparr can reach Cove at**, enter it with `http://` and Cove's port, such as
   `http://192.168.1.10:5073`.
3. Select **Try this address**.

If that fails too, open **Add the webhook in Whisparr yourself** and follow the steps there. See
[Import webhook](./settings#import-webhook).

### Whisparr refused the webhook

Whisparr reached Cove's address, but did not save the webhook, or Cove cannot confirm it. When the
message starts with _Whisparr refused the webhook_, correct what the rest of it names, then try again.

| Message                                                                                                                          | What to do                                                              |
| -------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------- |
| **Whisparr accepted the webhook, but Cove could not confirm it. Try again.** or **Cove could not finish the change. Try again.** | Try again. A second try does not add a second webhook.                  |
| **Cove could not register the webhook. Try again.**                                                                              | Nothing was sent to Whisparr. Check that it is running, then try again. |

To try again, select **Connect Whisparr to Cove** in the setup step. If setup is finished, select
**Change** beside **Import webhook** under **Connection**, then **Try this address**.

### Import a download that waits for you

Whisparr finishes some downloads but does not import them, most often because the name of the download does
not say which scene it is. The Whisparr Sync page then says _1 download needs a decision_.

1. Select **Review**.
2. Compare the name beside **Download** with the scene below it. The words that both have are marked.
3. If they are the same scene, select **Import**. This can take a minute. The torrent keeps seeding.
4. If they are not, [reject the download](#reject-a-download).

![The list Downloads that need a decision, with the name of each download above the scene Whisparr downloaded it for, and the buttons Reject and Import.](./img/stuck-downloads.jpg)

Whisparr does not check the scene. **Import** gives the file to the scene in the list, also when it is the
wrong one.

Some downloads have no **Import** button. Reject them, or select **Whisparr's queue** and decide there:

- Whisparr does not know the scene.
- The download is a movie or a JAV title, not a scene.
- The scene already has a file.
- Whisparr could not use the file. _Whisparr's reason_ says why.

**Import** also changes nothing when the download has several files. Cove then says so, and you reject it or decide in Whisparr.

#### Reject a download

You can reject only a download that Whisparr started itself. If you deleted its scene in Whisparr since then, Whisparr has no record of the release and cannot block it. Decide such downloads in Whisparr.

1. Select **Reject** beside the download.
2. To delete the downloaded files too, tick **Also delete file from disk**. A torrent then stops seeding. Without
   it, the files stay in your download client, and a torrent keeps seeding.
   The box is already ticked if you turned on **Delete file default** in Cove's settings.
3. Select **Reject**.

Whisparr puts the release on its blocklist and does not download it again. If the scene is monitored, Whisparr then
searches for another release. The dialog says whether it will. To stop that search, turn off **Redownload Failed** in
Whisparr, under **Settings → Download Clients**.

While downloads are paused, Whisparr finds no other release, and it does not search again after the pause. Select
**Search** for the scene then.

To allow the release again, remove it in Whisparr, under **Activity → Blocklist**.

You see **Also delete file from disk** only with the **Files** delete permission. See
[who can use it](./settings#who-can-open-and-change-these-settings).

### Files that did not reach your library

The card **Cove did not import these files from Whisparr** groups the files by reason, and most reasons
say what to do. These need more:

![The card for files Cove did not import from Whisparr, with a reason, a file under it and its Try again button.](./img/import-failed.jpg)

| Message                                                 | What to do                                                                                                                                                                                                         |
| ------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Not found in a library path**                         | If the folder Whisparr imported into is in a Cove library path, enter [that library path's path in Whisparr](./settings#library-paths). If it is not, add the folder as a library path. Then select **Try again**. |
| **Cove could not put the file in your library**         | The file is in a `.wsync` folder, which Cove's scan skips. Copy it into a library path yourself, then scan the library. Cove never deletes it.                                                                     |
| **Cove could not tell which scene the file belongs to** | Add the scene's StashDB or ThePornDB ID to its video, under **Remote IDs** on the **Edit** tab. If the page says _Whisparr did not send an ID for the scene._, Cove cannot try the file again.                     |
| **Cove has the file on a different video**              | If both videos are the same scene, merge them. If not, correct the ID on the video that has the wrong one.                                                                                                         |

- The card lists at most three files for each root folder. When it says _More files are not listed
  here._, a scan under **Settings → Operations → Scan & Generate** adds the others that are in a library
  path.
- A later import from the same root folder clears the files listed for that folder, except those listed
  for a setup or scene ID reason.
- **Dismiss all** asks you to confirm, then clears the card. No file is deleted.

### Try a file again

Fix the reason first. Then select **Try again** beside the file.

- If Cove imports the file, or a scan already added it, the file leaves the card.
- _Cove tried again and could not import this file._ The file is now under the reason Cove found this
  time.
- **The file is a feature movie.** Cove reads the movie from Whisparr again. If Whisparr does not answer or
  no longer has the movie, the file stays on the card.
- _Cove did not try \<file\> again. It is no longer listed here._ Reload the page.
- _Cove cannot try this file again._ Whisparr sent no ID for the scene, or the path is longer than 512
  characters. An ID you add in Whisparr later does not help. Import the file yourself, then select
  **Dismiss all**.

## Job results

The figures in a result are in [What the figures in a result
mean](./settings#what-the-figures-in-a-result-mean).

### A job says some files were not linked

Fix the cause, then run the same job again. If a message says that Cove could not read something from
Whisparr, check that Whisparr is running.

| Message                                                                                                                                                      | What to do                                                                                                                                                                                                                                                                                                             |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------ | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Some files were not linked. Whisparr does not have their scenes.**                                                                                         | To add them, select [**Add my scenes**](./how-to/link-your-files#link-the-files-of-a-studio-or-performer).                                                                                                                                                                                                             |
| **Some files were not linked. Their videos have no ID from the metadata source Whisparr uses.**                                                              | [Add the ID](#add-an-id) to each video.                                                                                                                                                                                                                                                                                |
| **Nothing was linked: These folders are not in a Cove library path.**                                                                                        | Add the folder that holds the files as a library path in Cove.                                                                                                                                                                                                                                                         |
| **Nothing under \<folder\> was linked: Whisparr has no file of the right size at …** or **Whisparr has a file of that size at more than one of the paths …** | Cove could not find this library path in Whisparr. Enter its path under [Library paths](./settings#library-paths).                                                                                                                                                                                                     |
| **Nothing under \<folder\> was linked: Cove cannot write inside that library path.**                                                                         | See [The library write access check fails](#the-library-write-access-check-fails).                                                                                                                                                                                                                                     |
| **Some files were not linked: they are on a different drive from the top of their library path. Nothing was copied.**                                        | A hard link works only on one drive, and Cove keeps the links in the top folder of the library path. Move the files to that drive.                                                                                                                                                                                     |
| **Some files were not linked: they are not on disk, or Cove cannot write to them.**                                                                          | For files that are gone, go to **Settings → Operations → Maintenance** in Cove and, beside **Clean**, select **Run**. For the others, on Linux, Cove must be able to write a file to link it. This is usually a file that Whisparr downloaded as another user. Give both users a group with write access to the files. |
| **Whisparr did not change 2 scenes whose files you deleted. …**, the same with **2 movies**, or **Whisparr did not change 2 more. …**                        | Check that Whisparr is running, then run a [library sync](./settings#library-sync). If the message stays, look for the reason in Whisparr, under **System → Log Files**.                                                                                                                                               |
| **Some files were not imported: Whisparr gave no quality for them.**                                                                                         | Check that Whisparr is running and can open the files. For a `.webm` file, Whisparr also needs **Analyze video files** on, in **Settings → Media Management**.                                                                                                                                                         |
| **Some files in the folders Whisparr was given were not put there by Cove, so they were left alone.**                                                        | Whisparr downloaded a file into a `.wsync` folder, and Cove could not put it in your library. Cove never deletes it. Copy it into a library path yourself, then scan the library.                                                                                                                                      |
| **No files were linked, and older scenes may not be monitored.**                                                                                             | A setup check failed. The studio or performer itself is monitored already. Fix the check. Then select **Monitor all scenes** again.                                                                                                                                                                                    |
| **Some scene lists could not be read.**                                                                                                                      | Select the same row again.                                                                                                                                                                                                                                                                                             |
| **Whisparr's answer about some scenes could not be read, so the job stopped. The job after the next scan tries their files again.**                          | Do nothing. If the message comes back after three scans, select **Link my file** on the scene that Cove's log names, and **Link my files** on the studios of your new files.                                                                                                                                           |

### Link the files a first sync missed

Whisparr needs several minutes to read the scenes of a large studio or performer that was just added. A
library sync does not wait for that, so **imported by Whisparr** can be lower than **files linked**. To
give Whisparr the other files:

1. On the Whisparr Sync page, under **Library sync**, select **Count again**.
2. If **Already in Whisparr** says that some entries have no file recorded, select **Sync library to
   Whisparr** again.
3. If the result of the last sync counted scenes as _not monitored_, turn on **Also monitor your scenes in
   Whisparr**, then select **Sync library to Whisparr**. Do this also when no entry lacks a file.

### A job ends with Whisparr stopped answering

Whisparr stopped while a job was running, for example because it restarted. After three requests with
no answer, the job stops and says _Whisparr stopped answering, so nothing more was sent to it. Start
Whisparr, then run this again._

Start Whisparr, then run the job again. Nothing is added twice. A scene counted as _not confirmed by
Whisparr_ got no answer, so Whisparr can have it already. After a library sync, [Cove's log names those
scenes](./settings#what-the-sync-result-says). If you changed a scene yourself during the job,
the job can change it back when you run it again.

If you started the job with **Monitor all scenes**, select that row again. If you started it with
**Monitor new releases**, select **Link my files**.

## The Whisparr icon, the Whisparr tab and library cards

_Whisparr's reason_ is Whisparr's own text, which can hold a folder path. Cove shows it only to an
account with the permission `files.read`. Without that permission, _The last download failed_ is not shown.

| Message                                                             | What to do                                                                                                                                                                                                                                                                                                      |
| ------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Nothing was monitored. \<number\> scenes skipped (…).**           | The reason is in the parentheses. For _not in Whisparr_, select **Add** first, then **Monitor**. For _no StashDB ID_, [add the ID](#add-an-id). For _excluded_, select **Remove exclusion** first.                                                                                                              |
| **Unable to import automatically**                                  | The download finished, and Whisparr could not import it. Select **Review download** on the card, or **Review** on the Whisparr Sync page, and [import it](#import-a-download-that-waits-for-you).                                                                                                               |
| **Import failed**, **Download failed** or **Download warning**      | Read _Whisparr's reason_. If there is none, look in Whisparr, under **Activity → Queue**.                                                                                                                                                                                                                       |
| **The last download failed**                                        | Read _Whisparr's reason_. To look for another release, select **Search**. The message goes when a later download is imported.                                                                                                                                                                                   |
| **Pending**                                                         | Whisparr is holding the download back, because of a delay you set or because the download client is not available. Look under **Activity → Queue**.                                                                                                                                                             |
| **\<number\> downloads** on a card                                  | Whisparr has more than one download of the scene that still runs. To see each one, open **Activity → Queue** in Whisparr.                                                                                                                                                                                       |
| **Whisparr does not have your file**                                | Whisparr can download the scene again. [Link the file](./how-to/link-your-files#link-the-file-of-one-scene).                                                                                                                                                                                                    |
| **Cove could not read this again. …**                               | The page shows older values. Select **Try again**.                                                                                                                                                                                                                                                              |
| **Cove could not confirm the change in Whisparr. Reload the page.** | After the reload, on a card or in the **Whisparr** tab, look at the status, or at the quality profile or the search name if you changed that. If it did not change, make the change again. In the menu of the round Whisparr icon, select **Link my files**, or **Monitor all scenes** again if you chose that. |
| **This video is a movie. Reload the page.**                         | The video became a [feature movie](./index.mdx#feature-movies-and-jav) after you opened the page, for example after a merge. Nothing was changed. Manage the movie in Whisparr.                                                                                                                                 |
| **Unknown** on a card                                               | Whisparr did not say whether it has the item. To ask again, hide the badges and show them again with the toolbar button.                                                                                                                                                                                        |

A **Whisparr** tab with no **Search** button is normal when the scene is in the download queue, is not in
Whisparr yet, or is excluded. While a download runs, the tab has **Remove download** in its place. The tab
of a [feature movie](./how-to/control-scenes#when-the-video-is-a-feature-movie) has no buttons that change it.

### Library cards show no status

First, [turn the badges on](./how-to/show-status-on-cards). The row under the toolbar then gives the
reason when no card has a badge.

- _Select Grid to see Whisparr status on the cards._ The other views have no badges.
- _Whisparr status shows only on video cards in Grid._ Images and galleries have no badge.

## The Missing tab

| Message                                                                                                   | What to do                                                                                                                                                                                                                                    |
| --------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Any message that ends with **Select Refresh to try again.**                                               | Select **Refresh**. If the message stays, check that Whisparr is running and that StashDB answers.                                                                                                                                            |
| **StashDB has no scenes for this studio. Check the ID under "Remote IDs" in its Edit dialog.**            | For a parent studio, open the page of a sub-studio. Each scene is under one studio, and Cove's **Include sub-studio content** does not change this tab. For any other studio, correct the ID, then select **Refresh**.                        |
| **Whisparr lists more scenes for this studio than Cove can read, so Cove cannot show which are missing.** | Open the studio in Whisparr. Cove reads at most 100,000 scenes for one studio or performer.                                                                                                                                                   |
| **You own every scene Whisparr has for this studio.**                                                     | Whisparr can have fewer scenes than StashDB. If you expected more, see [The list is incomplete or stops growing](#the-list-is-incomplete-or-stops-growing).                                                                                   |
| **This scene is excluded. To remove the exclusion, select Filters → Status → Excluded.**                  | If the scene is not in that list, go to **Settings → Import Lists → Import List Exclusions** in Whisparr and remove it there.                                                                                                                 |
| **Cove could not confirm the change in Whisparr. Reload the page.**                                       | On a card: after the reload, look at its status. If it did not change, select the same button again. After **Add to Whisparr**: if Whisparr has the studio after the reload, select **Link my files** in the menu of the round Whisparr icon. |

### The list is incomplete or stops growing

- **The box says _This list is incomplete_ or _This list can be incomplete_.** Whisparr added the studio
  or performer because of one scene, and does not add the others. Select **Add all scenes to
  Whisparr**. Nothing is monitored or downloaded.
- **The list is still growing.** It updates by itself. If it stops, select **Refresh** later.
- **The count stops below the count of StashDB.** Whisparr does not add a scene on its exclusion list.
  The line above the cards then ends with _It does not add scenes that are on its Import List
  Exclusions._ To list such a scene, remove it in Whisparr, under **Settings → Import Lists → Import
  List Exclusions**, then select **Refresh & Scan** on the studio. The count leaves out a scene that
  StashDB deleted, also while Whisparr still has it.
