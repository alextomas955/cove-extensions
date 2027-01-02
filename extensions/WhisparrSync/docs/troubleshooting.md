---
id: troubleshooting
title: Troubleshooting
sidebar_position: 4
description: What to do when a Whisparr Sync message does not say enough, or when something does not work and there is no message.
---

Search this page for the first words of your message. If the message already says what to do, it may not be
listed here.

The messages here name StashDB. If Whisparr uses ThePornDB, yours name ThePornDB. Messages about a
performer say "this performer" where these say "this studio".

## Connection and setup

### Test connection fails

| Message                                                                 | What to do                                                                                                                                                                                                                                                                                                                  |
| ----------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Cove could not reach Whisparr at \<address\>. …**                     | Check that Whisparr is running. In Docker, do not use `localhost`. Enter Whisparr's container name and port, such as `http://whisparr:6969`. This works only if both containers are on the same Docker network. If they are not, enter the IP address of the computer Whisparr runs on, such as `http://192.168.1.10:6969`. |
| **\<address\> is not the Whisparr API. …**                              | Something else answers there. Cove does not follow an address that sends it on to another server or port, so enter the final address.                                                                                                                                                                                       |
| **That address is Whisparr \<version\>, but Whisparr Sync needs v5. …** | Whisparr Sync works with Whisparr v5 only. Use its latest version.                                                                                                                                                                                                                                                          |
| **Whisparr \<version\> is too old for Whisparr Sync. …**                | Update Whisparr to the latest version. See [Whisparr is too old](#whisparr-is-too-old).                                                                                                                                                                                                                                     |

### A setup check fails

The setup steps at the top of the Whisparr Sync page list each check that fails. After you change
something in Whisparr, select **Check again**.

| Check                    | What to do                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                             |
| ------------------------ | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Whisparr connection**  | In the first setup step, correct the address or the key, then select **Save changes**. See [Test connection fails](#test-connection-fails).                                                                                                                                                                                                                                                                                                                                                                                                                            |
| **Metadata source**      | Finish Whisparr's first-time setup, which asks for the source.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                         |
| **Cove metadata server** | This check only warns, but Cove imports nothing from Whisparr until it passes. In Cove, go to **Settings → Data Sources & Data → Metadata Servers** and add the server with its API key. Cove then imports the waiting files within 15 minutes.                                                                                                                                                                                                                                                                                                                        |
| **Root folder**          | See [The Root folder check fails](#the-root-folder-check-fails).                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                       |
| **File renaming**        | Select **Turn it off** on the check. If Whisparr refuses, go to its **Settings → Media Management** and select **Show Advanced**. In **File Management**, turn **Automatically Rename Folders and Files** off, then save. If the check only warns, see [File renaming warns while Renamer is on](#file-renaming-warns-while-renamer-is-on).                                                                                                                                                                                                                            |
| **Scene folders**        | Select **Use one folder per studio** on the check. If Whisparr refuses, go to its **Settings → Media Management**. In **Scene Folder Format**, remove the last folder if it is named for the scene, its date or its year, so that the format ends with the studio, such as `scenes/{Studio CleanTitle}`. A year can stand before the studio. Then save. If Whisparr does not save, turn **Rename Scenes** on to see **Standard Scene Format**, and add `{Release Date}` to it. After you save, turn **Rename Scenes** off again if it was off. Whisparr moves no file. |
| **Hard links**           | This check only warns. Select **Turn it on** on the check. If Whisparr refuses, go to its **Settings → Media Management**. In **Importing**, turn **Use Hardlinks instead of Copy** on, then save.                                                                                                                                                                                                                                                                                                                                                                     |
| **Import webhook**       | The webhook is how Whisparr tells Cove that a download is finished. In the second setup step, select **Connect Whisparr to Cove**.                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| **Monitor New Items**    | This check only warns. In Whisparr, go to **Settings → General** and turn **Monitor New Items** on, then save. With it off, Whisparr does not download the new scenes of a studio or performer you monitor.                                                                                                                                                                                                                                                                                                                                                            |
| **Title search**         | This check only warns, and it matters only if your searches find nothing. Select **Search by title too** on the check. If Whisparr refuses, go to its **Settings → Indexers** and select **Show Advanced**. Turn **Search Title Only** on, then save.                                                                                                                                                                                                                                                                                                                  |

When Cove cannot read a Whisparr setting, the check says so. Check that Whisparr is running.

### The Root folder check fails

Cove finds a download only in a Whisparr root folder that is one of Cove's library paths, or a folder inside one.
One such folder is enough. Beside it, another root folder only warns, and Cove adds nothing to that one.

| Message                                                                                                                       | What to do                                                                                                                                                                                                                                                                                                                                                                 |
| ----------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Add a root folder in Whisparr's Settings → Media Management.**                                                              | Whisparr has none. Add the folder that holds your videos, at the path Whisparr has for it.                                                                                                                                                                                                                                                                                 |
| **Cove does not know which of its library paths this is. …**                                                                  | If the folder is one of Cove's library paths, enter its path under **Path in Whisparr**, then select **Save**. If Whisparr has only a folder inside a library path, add that folder as a library path of its own in Cove, and scan one video in it. If you do not use the folder in Cove, you can leave a warning as it is. See [Library paths](./settings#library-paths). |
| **Cove needs one scanned video to find this folder. See Library paths below.**                                                | Add one video to the folder. In Cove, scan the library under **Settings → Operations → Scan & Generate**. Then select **Check again**. If Cove has no video at all yet, this only warns, and the first download from Whisparr can be that video.                                                                                                                           |
| **Cove does not know which of its library paths this is, because it cannot find the newest videos of one of them on disk. …** | Connect the drive of that library path, then select **Check again**. If its videos are gone, add one video to it, scan the library and select **Check again**. If you do not use the path any more, remove it in Cove under **Settings → Library → Paths & Storage**.                                                                                                      |

### Whisparr cannot reach Cove

The page says _Whisparr could not reach Cove at these addresses:_ and lists each address with the
reason:

| Reason                                                   | What it means                                                                                                                                                          |
| -------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| the connection was refused                               | Nothing answers on that port at that address. From inside a container, `localhost` is the container itself.                                                            |
| something other than Cove answered                       | A login page or another program answers there, or the address redirects from `http://` to `https://`. Enter the `https://` address, or one that reaches Cove directly. |
| no answer                                                | The address is on a network Whisparr cannot reach, or a firewall blocks the call.                                                                                      |
| not a full address with http:// or https:// at the start | Enter the full address, such as `http://192.168.1.10:5073`.                                                                                                            |
| Whisparr gave no reason                                  | Look in Whisparr's **System → Log Files**.                                                                                                                             |
| Other words                                              | Whisparr's own answer, such as an HTTP error from something other than Cove at that address.                                                                           |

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

### Cove asks you to sign in after you connect {#connecting-signs-you-out}

When Whisparr calls Cove at some addresses, such as `host.docker.internal`, Cove turns its sign-in on
and refuses the call. The page warns you before you connect: _Connecting Whisparr to Cove can turn on
Cove's sign-in. Cove then asks you to sign in, or to set a password if you have none._

1. Sign in with your Cove owner account. If it has no password yet, Cove shows **Owner setup**: enter a
   username and a password, then select **Set owner sign-in**.
2. Select **Connect Whisparr to Cove** again.

An IP address on your network, such as `192.168.1.10`, or a container name does not turn sign-in on.

### Whisparr is too old

Whisparr Sync works only with the latest versions of Whisparr v5. With an older one, Whisparr Sync is off: its
pages say that Whisparr is too old, and Cove imports nothing and changes nothing in Whisparr.

1. Update Whisparr to the latest version. In Docker, pull the image again and recreate the
   container.
2. On the settings page, select **Test connection**.

Within 15 minutes, Cove imports what Whisparr downloaded in the meantime. If you had
[paused downloads](./settings#pause-downloads), they stay paused. You can resume them after the update.

### File renaming warns while Renamer is on

Whisparr's **Rename Movies** or **Rename Scenes** is still on, and Cove could not turn it off. This
blocks nothing, but new downloads arrive under Whisparr's name.

1. Select **Check again**. Cove tries the change again.
2. If the warning stays, in Whisparr go to **Settings → Media Management**. In **Movie Naming**, turn
   **Rename Movies** and **Rename Scenes** off, then save.
3. If Whisparr does not save, it marks a naming format that it no longer accepts. Correct that format,
   then save again.

### Give Cove's container write access

Cove needs write access to your library to delete, move and rename its files. In Docker, run Cove as the user that owns
your library, which is normally the user Whisparr runs as. [Cove may not change your
files](/extensions/renamer/troubleshooting#cove-may-not-change-your-files) has the steps. They are the same without
Renamer.

### You cannot find a Whisparr tab or icon

- **The Whisparr tab of a video.** Open the video. In the column of icons at the left, select the puzzle
  piece. Move the pointer over an icon to read its name. [Control one
  scene](./how-to/control-scenes#control-one-scene) shows it.
- **The Missing tab.** It is the last tab under the details of a studio or performer.
- **The round Whisparr icon.** On a studio or performer page, it is directly left of **Edit**. On the
  **Videos**, **Studios** and **Performers** pages, it is directly left of **+ New**.

If they are not there:

1. In Cove, go to **Settings → Extensions → Installed Extensions**. The button beside Whisparr Sync must say
   **Enabled**.
2. Reload the page.
3. Ask an administrator if your role has the permissions `extensions.read` and
   `com.alextomas955.whisparrsync.use`. Cove offers the second one after its first restart with Whisparr
   Sync installed.

## Things that are waiting for you

When something needs you, the bar **Waiting for you** is at the top of the Whisparr Sync page. It says what waits, such
as _3 downloads need a decision, 6 files not imported_. Select **Review** to open the page **Waiting for you**, which
shows one or both of these lists:

- **Downloads that need a decision**: [import](#import-a-download-that-waits-for-you) or
  [reject](#reject-a-download) each one.
- **Cove did not import these files**: [find what to do](#files-that-did-not-reach-your-library) for each one.

_At least_ before the number of files means that the list does not show all of them.

### Import a download that waits for you

Whisparr finishes some downloads but does not import them, most often because the name of the download does
not say which scene it is.

1. On the Whisparr Sync page, select **Review**. The downloads are under **Downloads that need a decision**.
2. Compare the name beside **Download** with the scene above it. The words that both have are marked.
3. If they are the same scene, select **Import**. This can take a minute. The torrent keeps seeding.
4. If they are not, [reject the download](#reject-a-download).

![The list Downloads that need a decision, with the scene above the name of each download, and the buttons Import and Reject.](./img/stuck-downloads.jpg)

Whisparr does not check the scene, so **Import** gives the file to the scene in the list even if it is the wrong
one.

Some downloads have no **Import** button. Reject them, or select **Whisparr's queue** and decide there:

- Whisparr does not know the scene.
- The download is a movie or a JAV title, not a scene.
- The scene already has a file.
- Whisparr could not use the file. _Whisparr's reason_ says why.

If _Whisparr's reason_ is _No files found are eligible for import_, Whisparr does not find the file, so do not
reject the download. Most often your download client runs on another computer or in another container, and
names the folder in another way than Whisparr does:

1. Compare the folder in the reason with the folders that Whisparr can open.
2. In Whisparr, go to **Settings → Download Clients → Remote Path Mappings** and select **+**. **Host** is
   the host in the settings of your download client. **Remote Path** is the folder as the download client names it. **Local Path** is the same folder as Whisparr opens it.
3. Save. Whisparr imports the download by itself after about a minute.

**Import** also changes nothing when the download has several files. Cove then says so, and you reject it or decide in Whisparr.

### Reject a download

You can reject only a download that Whisparr started itself. If you deleted its scene in Whisparr since then, Whisparr has no record of the release and cannot block it. Decide such downloads in Whisparr.

1. Select **Reject** beside the download.
2. To delete the downloaded files too, select **Also delete file from disk**. A torrent then stops seeding. Without
   it, the files stay in your download client, and a torrent keeps seeding. The box is already selected if you turned
   on **Delete file default** in Cove's settings.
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

On the page **Waiting for you**, the list **Cove did not import these files** has one card for each thing that
you can do. Most cards say enough. These need more:

![The list Cove did not import these files, with a card for each thing to do. Each file in a card has its own Try again button, and Dismiss all files is below the list.](./img/import-failed.jpg)

| Message                              | What to do                                                                                                                                                                                                                                                                    |
| ------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Check that Whisparr is running**   | If Whisparr runs, the connection to it can be wrong. If the setup at the top of the Whisparr Sync page says that the connection fails, [fix it](./settings#connection).                                                                                                       |
| **Check the library paths in Cove**  | If the folder Whisparr imported into is in a Cove library path, enter [that library path's path in Whisparr](./settings#library-paths). If it is not, add the folder as a library path. If the file is in more than one library path, keep one copy or remove the extra path. |
| **Merge the videos**                 | Cove has the scene more than once, or has the file on a different video. If the videos are the same scene, merge them. If not, correct the ID on the video that has the wrong one.                                                                                            |
| **Add the scene's ID**               | Add the scene's StashDB or ThePornDB ID to its video, under **Remote IDs** on the **Edit** tab.                                                                                                                                                                               |
| **Try again, then scan the library** | If **Try again** fails, the reason is in Cove, under **Settings → System Info → Logs**.                                                                                                                                                                                       |
| **Run Clean, then scan the folder**  | Follow the steps of [A scan does not add the file](#a-scan-does-not-add-the-file). The file stays in this list until you select **Dismiss all files**.                                                                                                                        |

- The list has at most three files for each root folder. When there are more, the card **Scan the library**
  shows. A scan under **Settings → Operations → Scan & Generate** adds the others that are in a library path.
- A file that Whisparr replaced with a better one, or that you deleted from its scene in Whisparr, leaves the
  list by itself within 15 minutes. If you deleted the whole scene, select **Dismiss all files**.
- **Dismiss all files** asks you to confirm, then removes these files from the list. You cannot undo it, but no file
  is deleted. Select it once a scan has added the files.

### Try a file again

Fix the problem first. Then select **Try again** beside the file.

- If Cove imports the file, or a scan already added it, its row changes to **Imported**.
- _Cove tried again and could not import this file._ The file is now on the card for the reason Cove found this
  time.
- _Cove cannot try this file again._ Whisparr sent no ID for the scene, or the path is longer than 512
  characters. An ID you add in Whisparr later does not help. Do what the card of the file says and scan the
  library. When the file is in your library, select **Dismiss all files**.
- **You cannot select Try again.** Whisparr is not connected, it refused the API key, or it is too old for
  Whisparr Sync. The sentence above the files says which. Fix that first.
- **The file is a feature movie.** Cove reads the movie from Whisparr again. If Whisparr does not answer or
  no longer has the movie, the file stays in the list.

### A scan does not add the file

Cove can know the file without having a video for it. Connect all your drives first, because **Clean** also removes the
videos whose files it does not find.

1. In Cove, go to **Settings → Operations → Maintenance** and, beside **Clean**, select **Run**.
2. Go to **Settings → Operations → Scan & Generate** and open the options of **Scan**.
3. Turn on **Force rescan (ignore mtime)**. Without it, Cove can skip a folder in which nothing changed.
4. Under **Selective scan**, select the folder of the file. This scan reads every file in it again.
5. Run the scan, then make sure that the file is in your library.
6. Set both options back, because Cove keeps them for the next scan.

## Downloads and searches

### A download does not appear in Cove

Check these in order:

1. On the Whisparr Sync page, the **Import webhook** check passes. If not, select **Connect Whisparr to
   Cove**.
2. The Whisparr Sync page does not show the bar [**Waiting for you**](#things-that-are-waiting-for-you). If it does,
   select **Review**. The download or its file can be in one of the lists.
3. Whisparr has finished. If the video's **Whisparr** tab, or the card on the
   **Missing** tab, says **Waiting to import**, look in Whisparr, under **Activity → Queue**.
4. The page does not say _No import yet._ If it does, and Whisparr has imported a file since you
   connected it, the webhook address can be wrong. Under **Connection**, select **Change** beside
   **Import webhook**, check the address and select **Try this address**.

Every 15 minutes, Cove also imports the files that the webhook missed. It does not import:

- what Whisparr imported more than 5 minutes before you connected it
- a video that you deleted, unless Whisparr downloads it again

### A search finds nothing

_Whisparr is searching for this scene._ means only that the search started. If the badge does not
change after a few minutes, select **Refresh** on the **Missing** tab. If it still does not change, look
in Whisparr:

1. **Settings → Indexers** has at least one indexer, a site that Whisparr searches.
2. **Settings → Download Clients** has a download client, the program that downloads.
3. **Activity → Queue** shows the download, if Whisparr found one.

If all this is correct, select **Choose a release** on the **Whisparr** tab of the video or on the card. It
lists what your indexers have and why Whisparr refused it, and you can [download one
yourself](./how-to/control-scenes#choose-a-release-yourself).

If that list is empty, no indexer has the scene now, or the search does not fit the names on the site. Try a newer
scene to test the search.

When you select several videos, **Search** acts only on the monitored ones. **Search for better files** acts only on
scenes that have a file in Whisparr below the quality at which their profile stops, and only if the profile allows
upgrades.

By default, Whisparr searches only by studio and date. A site that names its releases by title may then
return nothing. To search by title too:

1. In Cove, go to **Settings → Extensions → Whisparr Sync**.
2. On **Title search**, select **Search by title too**. Cove turns on **Search Title Only** in Whisparr.

This adds one search per scene on each indexer. The other searches do not change.
If **Title search** is among the checks that passed, Whisparr searches by title already.

If the releases of a studio have another studio name than Whisparr, [give Whisparr that
name](./how-to/monitor-studio-or-performer#search-with-another-studio-name).

### Whisparr downloads a scene you deleted

Cove unmonitors a scene after you delete its last file, unless [When you delete a file in
Cove](./settings#when-you-delete-a-file-in-cove) is **Leave it monitored**. Whisparr can still download it when:

- **You selected Monitor all scenes afterwards.** That monitors the scene again. Choose **Exclude it** to
  keep deleted scenes out.
- **Cove neither linked the file nor imported it from Whisparr.** Cove cannot tell which scene it was for.
  Unmonitor or exclude the scene before you delete it.
- **Cove did not tell Whisparr**, for one of the reasons below.

#### Cove did not tell Whisparr

- **You deleted the file outside Cove, and did not run Clean.** Cove tells Whisparr only when **Clean** removes the
  video.
- **You deleted a folder directly in a library path, outside Cove.** Cove cannot tell this from a drive that is not
  connected, so Whisparr is told nothing about the files Cove imported from it. Unmonitor or exclude their scenes
  yourself.
- **The drive with the file is not connected.** Its folder is then missing or empty. The first library sync with the
  drive tells Whisparr. Cove checks the library path and the first folder in it, so if a drive is mounted deeper, add its
  folder as a library path.
- **Cove cannot look for the file**, because it may not open the folder of the file, or because Whisparr has the file in
  a folder that is in none of your library paths. Correct that, then run a library sync.
- **The video has more than one file.** Whisparr is told only when all of them are deleted. If you delete the video in
  Cove and keep one of its files, Whisparr is told nothing. A merge that removes the files of the merged video from Cove
  counts as deleting that video.
- **Another video has the same scene.** The scene stays as it is, and Whisparr gets the file of the other video. This
  also happens after you merge two videos with the same ID, or delete one of two copies. A feature movie that has the ID
  of the scene does not count.
- **Whisparr has the file under another name or in another folder**, such as after Whisparr renamed or upgraded it.
- **Cove could not delete the file.** The video is gone from Cove, but the file is still on disk. Cove tries again, and
  the first Cove scan or library sync after it succeeds tells Whisparr. Cove needs write access to the folders that
  Whisparr makes. In Docker, [run Cove as the same user as Whisparr](#give-coves-container-write-access). On Windows, a
  program that has the file open can also stop Cove.
- **Whisparr did not take the change.** The next Cove scan or library sync tries again.

### A download is not removed

After you [remove a download](./how-to/control-scenes#remove-a-download), a line can say that it is not removed:

- **Whisparr could not remove the download, so it is still running.** Whisparr did not reach your download client, or
  the client refused. Check **Settings → Download Clients** in Whisparr, then remove the download again.
- **Cove could not confirm that the download was removed.** Whisparr did not answer in time, or the
  download ended before Whisparr could remove it. Look in Whisparr, under **Activity → Queue**. If the
  download is still there, remove it there.
- **Cove could not finish the change.** Cove did not get an answer from Whisparr. Check that Whisparr is running,
  then remove the download again.
- **You need the Files delete permission to remove downloads.** Your account lost the **Files** delete
  permission after you opened the page. See [who can use it](./settings#who-can-open-and-change-these-settings).

You cannot remove a download that Whisparr shows as finished. Remove it in Whisparr, under **Activity → Queue**. If
it waits for you to import it, [reject it](#reject-a-download) instead.

If you see a download that still runs, but no **Remove download** and no **x**, your Cove account does not have the **Files** delete
permission. See [who can use it](./settings#who-can-open-and-change-these-settings).

### Both files stay after a download

Whisparr deletes the old file only if it had that file. If the file was not linked, both files stay. Neither
Whisparr nor Cove deletes the old one. What to do depends on [When Whisparr replaces a
file](./settings#when-whisparr-replaces-a-file).

With **Keep other files of the scene**:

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

### Whisparr cannot import an upgrade of a linked file

Whisparr's queue says _Access to the path … is denied_ and names a folder of your library. Whisparr puts the
better file beside the old one and deletes the old one, so its user must be able to write in that folder.

If Cove runs in its `cove-app` Docker image, run it as the user Whisparr runs as. See [Give Cove's container write
access](#give-coves-container-write-access).

If not, give the users of Cove and Whisparr one group, and let that group write in the library path. On Linux, this
covers the folders you have and the ones that Cove makes later:

```bash
setfacl -R -m g:media:rwX,d:g:media:rwX /path/to/library
```

Replace `media` with your group. Whisparr imports the download the next time it checks its queue.

### Whisparr does not replace a file with a better one

The scene's quality profile does not allow upgrades, or the file already has the quality shown as
**Upgrades until** on the video's **Whisparr** tab. [Choose another
profile](./how-to/control-scenes#change-the-quality-profile-of-a-scene) for the scene, or change the
profile itself in Whisparr, under **Settings → Profiles**.

### Renamer does not rename a download

1. On the Renamer page, under **Run & automation**, check that **Auto-rename on update** is on.
2. Open the video and check that it has a title and an ID under **Remote IDs**. Renamer names the file from the
   details that Cove saved. If they are missing, [add the ID](#add-an-id).
3. Save the video. Renamer then tries again.

### A deleted file still takes space

When you delete a video with its file, the file is gone from your library. Its space is not free yet when:

- **The torrent client still has the file.** It keeps a hard link of its own while it seeds. Remove the
  torrent with its files in the torrent client.
- **Whisparr kept it.** If **Recycling Bin** is set in Whisparr's **Settings → Media Management**, a file that
  Whisparr replaced or deleted stays there for some days.
- **Cove could not delete the file.** See [When you delete a file in
  Cove](./settings#when-you-delete-a-file-in-cove).
- **You deleted only the video.** Cove deletes the file only if you select that in the dialog.

## Scenes that show as missing, and IDs

### A scene you have shows as missing {#videos-with-no-id}

Cove finds the scenes you have by the ID on each video. A video with no ID can show on the **Missing**
tab as a scene you do not have, and Whisparr can then download it again. A line above the cards counts
these videos, such as _40 of your 153 videos have no StashDB ID._

1. On that line, select **show these videos**. The **Videos** tab opens with only those videos.
2. Move the pointer over a card and select the checkbox in its top left corner. Do the same for the
   other videos.
3. In the bar above the cards, select **Research**. Under **Sources**, select the one Whisparr uses,
   StashDB or ThePornDB, then select **Research** at the bottom of the dialog.
4. When the job is finished, go back to the **Missing** tab and select **Refresh**.

Research matches a video by its file fingerprint and adds the ID when it is sure enough. If it finds few
matches, go to **Settings → Operations → Scan & Generate** and generate **Perceptual hashes (phash)**,
then select **Research** again. For a video it still does not match, use the
[Tagger](#add-ids-with-the-tagger) or [add the ID](#add-an-id) yourself.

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

### A studio, performer or video has no ID, or the wrong one

Whisparr finds a studio, performer or scene by its ID from one metadata source, StashDB or ThePornDB.
An ID from the other source does not count. A card in this state has the badge **No usable ID**. Move
the pointer over it to see which source the ID must come from.

- **No ID.** [Add the ID](#add-an-id) from the source Whisparr uses.
- **More than one ID.** Remove the wrong ones, in the same place.
- **A wrong ID.** For a download, Cove can [find the right scene, for
  you to accept](./how-to/control-scenes#when-cove-finds-a-better-scene). Otherwise, correct it in the same place, then select
  **Refresh** on the **Missing** tab. The file of a video [goes to the right scene by
  itself](./how-to/change-a-linked-file#change-the-id-of-a-video).

### The list is incomplete or stops growing

- **The box says _This list is incomplete_ or _This list may be incomplete_.** Whisparr added the studio
  or performer because of one scene, and does not add the others. Select **Add all scenes to
  Whisparr**. Nothing is monitored or downloaded.
- **The list is still growing.** It updates by itself. If it stops, wait some minutes, then select **Refresh**.
- **The count stops below the count of StashDB.** Whisparr does not add a scene on its exclusion list.
  The line above the cards then ends with _It does not add scenes that are on its exclusion list._ To list such a scene, remove it in Whisparr, under **Settings → Import Lists → Import
  List Exclusions**, then select **Refresh & Scan** on the studio. The count leaves out a scene that
  StashDB deleted, also while Whisparr still has it.

### Older scenes do not appear

Whisparr puts older scenes on its exclusion list when a studio or performer has a start date and Whisparr
has no tag name for this. **Monitor new releases** in Cove fills in the name first. Scenes that were
already on the list stay there, also when you change to **Monitor all scenes**. To get them:

1. In Whisparr, go to **Settings → General**. Check that **Exclude Studio's after date Scenes Tag** and
   **Exclude Performer's after date Scenes Tag** have a name, such as `start-date`.
2. Go to **Settings → Import Lists → Import List Exclusions** and remove the scenes.
3. Open the studio or performer in Whisparr and select **Refresh & Scan**.
4. In Cove, on the **Missing** tab, select **Refresh**.

## Messages

### Messages on any page

| Message                                                                                                                       | What to do                                                                                                                                                                                                                                                                                                                                                                                                     |
| ----------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Cove could not reach Whisparr. Check that Whisparr is running.**                                                            | Start Whisparr, wait 10 seconds, then select **Try again** or **Refresh**. If Whisparr is running, it can be too slow to answer, for example because its disk is busy. Try again. If that does not help, see [Test connection fails](#test-connection-fails). After an action: start Whisparr, then reload the page. Unless the message has _Nothing was changed._, Whisparr can have made the change already. |
| **Whisparr refused the API key. …**                                                                                           | Copy the key again, into **Connection** on the Whisparr Sync page. The address is correct.                                                                                                                                                                                                                                                                                                                     |
| **Whisparr is too old for Whisparr Sync. Update Whisparr to the latest version.**                                             | See [Whisparr is too old](#whisparr-is-too-old).                                                                                                                                                                                                                                                                                                                                                               |
| **Whisparr Sync setup is not finished. Fix the \<check\> check in …**                                                         | See [A setup check fails](#a-setup-check-fails).                                                                                                                                                                                                                                                                                                                                                               |
| **You need the … permission to …**, **You need permission to …** or **To make changes in Whisparr, you need permission to …** | Ask an administrator to add the permission that the message names to your role, then reload the page. The Videos view permission is `videos.read`. The permission to configure extensions is `extensions.configure`. The permission to use Whisparr Sync is `com.alextomas955.whisparrsync.use`, and Cove offers it after its first restart with Whisparr Sync installed.                                      |
| **Cove could not confirm that the job started. Check Settings → Operations → Jobs.**                                          | Look there before you select the button again, because the job can be running.                                                                                                                                                                                                                                                                                                                                 |
| **Cove could not read which metadata source Whisparr uses.**                                                                  | Open Whisparr and finish its first-time setup, which asks for the source.                                                                                                                                                                                                                                                                                                                                      |
| **Whisparr's answer is too large for Cove to read.**                                                                          | Make the change in Whisparr.                                                                                                                                                                                                                                                                                                                                                                                   |

### Cove could not count the scenes

The confirmation of **Monitor all scenes** says _Cove could not count them._ or, for a selection, _Cove could
not count the other 2._ You can still confirm. The usual reasons:

- The studio or performer has no ID from the source Whisparr uses, or more than one. Cove cannot monitor it
  in Whisparr either. [Correct the ID](#a-studio-performer-or-video-has-no-id-or-the-wrong-one) first.
- StashDB or ThePornDB did not answer in time, or Cove has no working metadata server for it. Check
  **Settings → Data Sources & Data → Metadata Servers**.
- You selected more than five studios or performers, and Whisparr uses ThePornDB. Cove does not count so
  many there.

### Cove could not fill in the tag names

**Monitor new releases** needs two tag names, and Whisparr did not take them, so nothing was monitored. Enter
the names yourself in Whisparr, under **Settings → General**, and save. If Whisparr shows an error when you save,
correct that setting first. Then select **Monitor new releases** again.

### The Whisparr icon, the Whisparr tab and library cards

_Whisparr's reason_ is Whisparr's own text, which can hold a folder path. Cove shows it only to an
account with the permission `files.read`. Without that permission, _The last download failed_ is not shown.

| Message                                                             | What to do                                                                                                                                                                                                                                                                                                       |
| ------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Nothing was monitored. \<number\> scenes skipped (…).**           | The reason is in the parentheses. For _not in Whisparr_, select **Sync my scenes** first, then **Monitor**. For _no StashDB ID_, [add the ID](#add-an-id). For _excluded_, select **Remove exclusion** first.                                                                                                    |
| **Unable to import automatically**                                  | The download finished, and Whisparr could not import it. Select **Review download** on the card, or **Review** on the Whisparr Sync page, and [import it](#import-a-download-that-waits-for-you).                                                                                                                |
| **Import failed**, **Download failed** or **Download warning**      | Read _Whisparr's reason_. If there is none, look in Whisparr, under **Activity → Queue**.                                                                                                                                                                                                                        |
| **The last download failed**                                        | Read _Whisparr's reason_. To look for another release, select **Search**. The message goes when a later download is imported.                                                                                                                                                                                    |
| **Pending**                                                         | Whisparr is holding the download back, because of a delay you set or because the download client is not available. Look under **Activity → Queue**.                                                                                                                                                              |
| **\<number\> downloads** on a card                                  | Whisparr has more than one download of the scene that still runs. To see each one, open **Activity → Queue** in Whisparr.                                                                                                                                                                                        |
| **Whisparr does not have your file**                                | Whisparr can download the scene again. [Link the file](./how-to/link-your-files#link-the-file-of-one-scene).                                                                                                                                                                                                     |
| **Cove could not refresh this. …**                                  | The page shows older values. Select **Try again**.                                                                                                                                                                                                                                                               |
| **Cove could not confirm the change in Whisparr. Reload the page.** | After the reload, on a card or in the **Whisparr** tab, look at the status, or at the quality profile or the search name if you changed that. If it did not change, make the change again. In the menu of the round Whisparr icon, select **Sync my scenes**, or **Monitor all scenes** again if you chose that. |
| **This video is a movie. Reload the page.**                         | The video became a [feature movie](./how-to/feature-movies) after you opened the page, for example after a merge. Nothing was changed. Manage the movie in Whisparr.                                                                                                                                             |
| **Unknown** on a card                                               | Whisparr did not say whether it has the item. To ask again, hide the badges and show them again with the toolbar button.                                                                                                                                                                                         |

A **Whisparr** tab with no **Search** button is normal when the scene is in the download queue, is not in
Whisparr yet, or is excluded. While a download runs, the tab has **Remove download** instead. The tab
of a [feature movie](./how-to/feature-movies) has no buttons that change it.

### Library cards show no status

First, [turn the badges on](./how-to/show-status-on-cards). The row under the toolbar then gives the
reason when no card has a badge.

- _Select Grid to see Whisparr status on the cards._ The other views have no badges.
- _Whisparr status shows only on video cards in Grid._ Images and galleries have no badge.

### The Missing tab

| Message                                                                                                   | What to do                                                                                                                                                                                                                                     |
| --------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Any message that tells you to select **Refresh**                                                          | Select **Refresh**. If the message stays, check that Whisparr is running and that StashDB answers.                                                                                                                                             |
| **StashDB has no scenes for this studio. Check the ID under "Remote IDs" in the studio's Edit dialog.**   | For a parent studio, open the page of a sub-studio. Each scene is under one studio, and Cove's **Include sub-studio content** does not change this tab. For any other studio, correct the ID, then select **Refresh**.                         |
| **Whisparr lists more scenes for this studio than Cove can read, so Cove cannot show which are missing.** | Open the studio in Whisparr. Cove reads at most 100,000 scenes for one studio or performer.                                                                                                                                                    |
| **You have every scene Whisparr has for this studio.**                                                    | Whisparr can have fewer scenes than StashDB. If you expected more, see [The list is incomplete or stops growing](#the-list-is-incomplete-or-stops-growing).                                                                                    |
| **This scene is excluded. To remove the exclusion, select Filters → Status → Excluded.**                  | If the scene is not in that list, go to **Settings → Import Lists → Import List Exclusions** in Whisparr and remove it there.                                                                                                                  |
| **Cove could not confirm the change in Whisparr. Reload the page.**                                       | On a card: after the reload, look at its status. If it did not change, select the same button again. After **Add to Whisparr**: if Whisparr has the studio after the reload, select **Sync my scenes** in the menu of the round Whisparr icon. |

## Job results

The figures in a result are in [What the figures in a result
mean](./settings#what-the-figures-in-a-result-mean).

### A job says some files were not linked

Fix the cause, then run the same job again. If a message says that Cove could not read something from
Whisparr, check that Whisparr is running.

One message can name several causes, such as _Some files were not linked, because they are not on disk or Whisparr gave
no quality for them._ After **Sync my scenes**, the page shows two messages at most. **Settings → Operations → Jobs** has
all of them.

| Some files were not linked, because …                                | What to do                                                                                                                                                       |
| -------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **… they are not on disk**                                           | If a drive is away, connect it. For files that are gone, go to **Settings → Operations → Maintenance** in Cove and, beside **Clean**, select **Run**.            |
| **… they are directly in a Whisparr root folder**                    | Whisparr can use a file only in a folder below its root folder. Move the files into one, then scan the library. One folder for all your files is enough.         |
| **… Whisparr still has them for their video's old scene**            | If the video has two IDs from the same source, remove the wrong one. If not, check that Whisparr is running, then run a [library sync](./settings#library-sync). |
| **… Whisparr gave no quality for them**                              | Check that Whisparr is running and can open the files. For a `.webm` file, Whisparr also needs **Analyze video files** on, in **Settings → Media Management**.   |
| **… Whisparr does not have their scenes**                            | To add them, select [**Sync my scenes**](./how-to/link-your-files#link-the-files-of-a-studio-or-performer).                                                      |
| **… their videos have no ID from the metadata source Whisparr uses** | [Add the ID](#add-an-id) to each video.                                                                                                                          |

| Other messages                                                                                                                                           | What to do                                                                                                                                                               |
| -------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Nothing was linked: These folders are not in a Cove library path.**                                                                                    | Add the folder that holds the files as a library path in Cove.                                                                                                           |
| **Nothing under \<folder\> was linked: Cove did not find this folder in Whisparr. …** or **Cove found this folder at more than one path in Whisparr. …** | Enter the path of this library path under [Library paths](./settings#library-paths).                                                                                     |
| **Nothing under \<folder\> was linked: Cove cannot find its newest videos on disk. …**                                                                   | Connect the drive. If the videos are gone, add one video to the folder and scan the library. Then run the job again.                                                     |
| **No files were linked, and older scenes may not be monitored.**                                                                                         | A setup check failed. The studio or performer itself is monitored already. Fix the check, then select **Monitor all scenes** again.                                      |
| **Some scene lists could not be read.**                                                                                                                  | Select the same row again.                                                                                                                                               |
| **Cove could not read Whisparr's answer about some scenes, so the job stopped. It tries again after the next scan.**                                     | Do nothing. If the message comes back after three scans, run a [library sync](./settings#library-sync), which adds the scenes that are missing and links the files.      |
| **Whisparr did not change 2 scenes whose files you deleted. …**, the same with **2 movies**, or **Whisparr did not change 2 more. …**                    | Check that Whisparr is running, then run a [library sync](./settings#library-sync). If the message stays, look for the reason in Whisparr, under **System → Log Files**. |

### Link the files a first sync missed

Whisparr needs several minutes to read the scenes of a large studio or performer that was just added. A
library sync does not wait for that, so it can say that some files were not linked. To give Whisparr the other
files:

1. On the Whisparr Sync page, under **Library sync**, select **Count again**.
2. If **Already in Whisparr** says that some scenes are without a file, select **Sync library to
   Whisparr** again.
3. If the result of the last sync counted scenes as _not monitored_, turn on **Also monitor your scenes in
   Whisparr**, then select **Sync library to Whisparr**. Do this also when no scene is without a file.

### A job ends with Whisparr stopped answering

Whisparr stopped while a job was running, for example because it restarted. After three requests with no answer,
the job stops and says _Whisparr stopped answering. Check that Whisparr is running, then run this again._

When you run the job again, nothing is added twice. A scene counted as _not confirmed by
Whisparr_ got no answer, so Whisparr can have it already. After a library sync, [Cove's log names those
scenes](./settings#what-the-sync-result-says). If you changed a scene yourself during the job,
the job can change it back when you run it again.

If you started the job with **Monitor all scenes**, select that row again. If you started it with
**Monitor new releases**, select **Sync my scenes**.

## Rare cases

### A file did not go to its new scene

After you [change the ID of a video](./how-to/change-a-linked-file#change-the-id-of-a-video), a job gives its file to the
new scene in Whisparr. The result of the job is under **Settings → Operations → Jobs**.

- **Cove could not read the file.** Its drive can be away, or you renamed the file outside Cove. Connect the drive,
  then run a Cove scan. The new scene gets the file once the scan finds it. If it is monitored, Whisparr can
  download it before that.
- **Whisparr was off, or a setup check failed.** Cove does the work once Whisparr answers and the checks pass.
- **The video has no ID, or two IDs from the same source.** Whisparr keeps the
  file for the old scene until the video has one ID. If one of the two IDs is wrong, remove it, because a library
  sync can give the file to both scenes.
- **Another video has the old scene.** The old scene stays monitored and gets the file of that video.
- **You changed the ID more than once.** Only the scene with the newest ID gets the file. A scene in between is
  unmonitored too, if a job had already ended for it. If not, it stays as it is in Whisparr, so one that is monitored
  can still download.

When you merge the video into one with the other ID, and the kept video has only that ID, the result depends on what
you choose for the files:

- **Attach the files to the kept video**, or **Merge into one video and keep every file** in the Duplicate Finder.
  The scene with the other ID gets the file, and the old scene is unmonitored.
- **Remove the files of the merged video.** The Duplicate Finder does this unless you choose otherwise. It counts as
  [deleting the merged video](./settings#when-you-delete-a-file-in-cove). If you also delete the file from disk, your
  setting decides what happens to the old scene. If the file stays on disk, Whisparr is told nothing. The old scene
  then stays monitored and keeps the file.

### A new scene is not monitored, or an older scene downloads

- **Monitor new releases wins for older scenes.** If the studio or any performer of an older scene is set to **Monitor
  new releases**, Whisparr adds the scene unmonitored, even if another of them is set to **Monitor all scenes**. To get
  it, select **Monitor** on it in the **Missing** tab.
- **A studio or performer added without monitoring can come first.** If a new scene also has a studio or another
  performer that you added without monitoring, Whisparr can add it through that one, unmonitored. To get the scene,
  select **Monitor** on it in the **Missing** tab.
- **A source can merge two performers.** Whisparr can then add the other one without the start date, and older scenes of
  that performer can download.

### Whisparr shows the wrong quality for a linked file

**Analyze video files** is off in Whisparr's **Settings → Media Management**. Whisparr then shows a low
quality, such as WEBDL-480p, and can download the scene again. Turn the setting on before you link
files. For a file that is already linked, change its quality on the scene's page in Whisparr.
