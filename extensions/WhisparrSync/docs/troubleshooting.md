---
id: troubleshooting
title: Troubleshooting
sidebar_position: 6.5
description: What each Whisparr Sync message means when something does not work, and what to do about it.
---

The messages here name StashDB. If Whisparr uses ThePornDB, yours name ThePornDB.

## Connection

### Test connection fails

**Connect** and **Test connection** give one of these answers when they fail:

| The page says                                                                           | What to do                                                                                                        |
| --------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------- |
| Enter the full Whisparr address, with http:// or https://.                              | Put `http://` or `https://` in front of the address.                                                              |
| Whisparr did not answer at \<address\>… / Cove could not reach Whisparr at \<address\>… | Check the address and the port, and that Whisparr is running. In Docker, do not use `localhost`.                  |
| Whisparr refused the API key…                                                           | Copy the key again. The address is correct.                                                                       |
| \<address\> is not the Whisparr API…                                                    | Something else answers at that address. Correct the address.                                                      |
| That address is \<app\> \<version\>… / That address is Whisparr \<version\>…            | Enter the address of a Whisparr v5. Whisparr Sync does not work with v2 or v3, or with another \*arr application. |

Enter the address Cove reaches Whisparr on. It can differ from the one your browser uses. If Cove runs
in a container, it is usually Whisparr's container name and port. Cove does not follow an address that
sends it on to another server or port.

### Whisparr v2 or v3 is refused

Whisparr Sync works with Whisparr v5 only. Whisparr v5 has no release channel yet, so use a develop
build.

### A page says Cove could not reach Whisparr

Check that Whisparr is running, then select **Try again**, or **Refresh** on the Missing tab. After a
failed try, wait 10 seconds before the next one, because Cove keeps the result that long.

### A job ends with Whisparr stopped answering

Whisparr stopped while a job was running, for example because it restarted. After three requests with
no answer, the job stops and says _Whisparr stopped answering, so nothing more was sent to it. Start
Whisparr, then run this again._

Start Whisparr, then run the job again. Nothing is added twice. A scene counted as _not confirmed by
Whisparr_ got no answer, so Whisparr can have it already.

### A page says your Cove account needs the Videos view permission

Your Cove role does not have the **Videos** view permission (`videos.read`). Ask an administrator to
add it, then reload the page.

### A page says your Cove account cannot change Whisparr

Your Cove role does not have permission to configure extensions (`extensions.configure`). You can see
what Whisparr has, but not change it. Ask an administrator to add the permission, then reload the
page.

## Setup checks

### A setup check fails

While a check fails, every action that changes Whisparr is unavailable. The setup steps at the top of
the settings tab list each failed check. After you change something, select **Check again**.

| Check                | How to fix it                                                                                                                                                                                                                                                                                                                                                                                                                                 |
| -------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr connection  | In the first setup step, correct the address or the key, then select **Save changes**. See [Test connection fails](#test-connection-fails).                                                                                                                                                                                                                                                                                                   |
| Metadata source      | Finish Whisparr's first-time setup, which asks for the source.                                                                                                                                                                                                                                                                                                                                                                                |
| Cove metadata server | This check only warns, but Cove imports nothing from Whisparr until it passes. In Cove, go to **Settings → Data Sources & Data → Metadata Servers** and add the server with its API key. Cove then imports the waiting files within 15 minutes.                                                                                                                                                                                               |
| Root folder          | If Whisparr has no root folder, add one in its **Settings → Media Management**. If a root folder is not in a Cove library path, add its folder as a library path in Cove, or remove it from Whisparr. If Cove cannot find the path Whisparr uses, enter it under **Library paths that need a path in Whisparr**. If Cove has scanned no video in the folder yet, add one and scan the library. See [Library paths](./settings#library-paths). |
| File renaming        | Select **Turn it off** on the check. If Whisparr refuses, go to its **Settings → Media Management** and select **Show Advanced**. In **File Management**, turn **Automatically Rename Folders and Files** off, then save. If the check only warns, see [File renaming warns while Renamer is on](#file-renaming-warns-while-renamer-is-on).                                                                                                   |
| Hard links           | Select **Turn it on** on the check. If Whisparr refuses, go to its **Settings → Media Management**. In **Importing**, turn **Use Hardlinks instead of Copy** on, then save.                                                                                                                                                                                                                                                                   |
| Library write access | See [The library write access check fails](#the-library-write-access-check-fails).                                                                                                                                                                                                                                                                                                                                                            |
| Import webhook       | In the second setup step, select **Connect Whisparr to Cove**.                                                                                                                                                                                                                                                                                                                                                                                |
| Monitor New Items    | This check only warns. In Whisparr, go to **Settings → General** and turn **Monitor New Items** on, then save. With it off, Whisparr does not download the new scenes of a studio or performer you monitor.                                                                                                                                                                                                                                   |

When Cove cannot read a Whisparr setting, the check says so. Check that Whisparr is running.

### File renaming warns while Renamer is on

Whisparr's **Rename Movies** or **Rename Scenes** is still on, and Cove could not turn it off. This
blocks nothing, but new downloads arrive under Whisparr's name.

1. Select **Check again**. Cove tries the change again.
2. If the warning stays, in Whisparr go to **Settings → Media Management**. In **Movie Naming**, turn
   **Rename Movies** and **Rename Scenes** off, then save.
3. If Whisparr does not save, it marks a naming format that it no longer accepts. Correct that format,
   then save again.

### A scene shows an extra file after a rename in Whisparr

**Rename Files** or **Preview Rename** was used on a scene that Cove linked. See
[Do not rename linked scenes in Whisparr](./linking#do-not-rename-linked-scenes-in-whisparr).

### The library write access check fails

The check names the library path.

- **Cove cannot write in the folder.** Give the user that Cove runs as write access to it. If Cove runs
  in Docker, see [Give Cove's container write access](#give-coves-container-write-access).
- **The storage refuses a second name.** Move the library to storage that supports hard links. Drives
  formatted as FAT32 or exFAT do not, and some network shares do not.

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

### A control or a job says Whisparr Sync setup is not finished

The message names the check that failed. Fix it as [A setup check fails](#a-setup-check-fails)
describes, then try again.

A job checks the setup again when it starts, because Whisparr's settings can change. If a check fails
then, nothing is sent to Whisparr. After **Monitor all scenes**, or **Monitor** on a performer, the
result can say _No files were linked and the older scenes were not monitored._ The studio or performer
itself is monitored by then. Fix the check, then select the same row again.

_The Whisparr address changed after its setup checks passed, so nothing more was sent to Whisparr. Try
again._ means that somebody saved a different address while the job was running. Start the job again.

## Import webhook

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

If Cove's container gets a new IP address after a restart, Cove gives Whisparr the new one by itself.

### Whisparr refuses the registration

Whisparr reached Cove's address, but the webhook is not saved, or Cove cannot confirm it:

| The page says                                                                                                             | What to do                                                                    |
| ------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------- |
| Whisparr refused the webhook. Whisparr said: …                                                                            | Correct what Whisparr names, then try again.                                  |
| Whisparr refused the webhook. The reason is in Whisparr's System → Log Files.                                             | Read the reason there, then try again.                                        |
| Whisparr refused the webhook and keeps the one it already has. …                                                          | Do what the rest of the sentence says, then try again.                        |
| Whisparr already has a connection named "Cove Whisparr Sync". Remove it in Whisparr's Settings → Connect, then try again. | Remove that connection in Whisparr, then try again.                           |
| Whisparr does not offer a Webhook connection. Check Whisparr's Settings → Connect.                                        | Check that Whisparr lists **Webhook** when you add a connection there.        |
| Whisparr accepted the webhook, but did not keep it. Try again.                                                            | Try again.                                                                    |
| Whisparr accepted the webhook, but Cove could not confirm it. Try again.                                                  | Try again. A second try does not add a second webhook.                        |
| Cove could not finish the change. Try again.                                                                              | Try again. A second try does not add a second webhook.                        |
| Cove could not register the webhook. Try again.                                                                           | Nothing was sent to Whisparr. Check that Whisparr is running, then try again. |

To try again, select **Connect Whisparr to Cove** in the setup step. If setup is finished, select
**Change** beside **Import webhook** under **Connection**, then **Try this address**.

### Connecting signs you out

When Whisparr calls Cove at some addresses, such as `host.docker.internal`, Cove turns its sign-in on
and refuses the call. The page warns you before you connect: _Connecting Whisparr to Cove can turn on
Cove's sign-in. Cove then asks you to sign in, or to set a password if you have none._

1. Sign in with your Cove owner account. If it has no password yet, Cove shows **Owner setup**: enter a
   username and a password, then select **Set owner sign-in**.
2. Select **Connect Whisparr to Cove** again.

An IP address on your network, such as `192.168.1.10`, or a container name does not turn sign-in on.

### The status line says no import has reached Cove

_No import yet._ is correct until Whisparr imports something. Whisparr's **Test** does not count. If
Whisparr has imported a file since you connected it, the webhook address can be wrong. Under
**Connection**, select **Change** beside **Import webhook**, check the address and select **Try this
address**.

### The page says the webhook secret is in the URL

The note reads _The webhook secret is in the URL, where proxies can log it._ Under **Connection**,
select **Change** beside **Import webhook**, then **Try this address**. The secret then goes in a
header. The note goes away after the next import.

## Imports

### A download does not appear in Cove

Check these in order:

1. The **Import webhook** check passes. If not, select **Connect Whisparr to Cove**.
2. Whisparr has finished. If the scene's **Whisparr** tab says **Waiting to import** or **Unable to
   import automatically**, look in Whisparr, under **Activity → Queue**.
3. The settings tab has no card _Cove did not import these files from Whisparr_. If it has, see [Files
   that did not reach your library](#files-that-did-not-reach-your-library).

Every 15 minutes, Cove also imports the files that the webhook missed. It does not import what Whisparr
imported more than 5 minutes before you connected it.

### Files that did not reach your library

The card _Cove did not import these files from Whisparr_, on the settings tab, groups the files by
reason:

| The page says                                       | What to do                                                                                                                                                                                     |
| --------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Not found in a library path                         | Add the folder Whisparr imported into as a Cove library path, with the same folders below it as Whisparr's root folder.                                                                        |
| Found in more than one library path                 | Remove the library path that is inside another one, or the extra copy of the file.                                                                                                             |
| Cove's own import failed                            | Read the reason in Cove's log, under **Settings → System Info → Logs**.                                                                                                                        |
| Cove could not put the file in your library         | See [A file Cove did not put there](#a-file-cove-did-not-put-there).                                                                                                                           |
| Outside Whisparr's root folders                     | In Whisparr, go to **Settings → Media Management**, select **Add Root Folder** and add the folder that holds the file.                                                                         |
| Cove could not read Whisparr's root folders         | Check that Whisparr is running.                                                                                                                                                                |
| Whisparr gave Cove no root folder                   | Add a root folder in Whisparr's **Settings → Media Management**, then select **Check again**.                                                                                                  |
| Cove had no library path                            | Add one in Cove, under **Settings → Library → Paths & Storage**.                                                                                                                               |
| More than one video has the scene's ID              | Select those videos on the Videos page, then select **Merge**.                                                                                                                                 |
| Cove could not tell which scene the file belongs to | Add the scene's StashDB or ThePornDB ID to its video, under **Remote IDs** on the **Edit** tab. If the page says _Whisparr did not send an ID for the scene._, Cove cannot try the file again. |
| Cove has the file on a different video              | If both videos are the same scene, merge them. If not, correct the ID on the video that has the wrong one.                                                                                     |

Then select **Try again** on each file. See [Try a file again](./settings#try-a-file-again).

- A later import from the same root folder clears the files listed for that folder, except those listed
  for a setup or scene ID reason.
- The card lists at most three files for each root folder. When it says _More files are not listed
  here._, a scan under **Settings → Operations → Scan & Generate** adds the others that are in a library
  path.
- If a scan already added a file, select **Try again** or **Dismiss all** to take it off the card.
- If the page says _Cove did not try \<file\> again. It is no longer listed here._, reload the page.
- If the card says _Cove could not check for files it did not import_, select **Try again** on it.

### A file Cove did not put there

A job says _Some files in the folders Whisparr was given were not put there by Cove, so they were left
alone._ Whisparr downloaded a file into a `.wsync` folder, and Cove could not put it in your library.
Cove never deletes it. Copy it into a library path yourself, then scan the library.

### The old file stays after an upgrade

When Whisparr replaces a file that Cove linked, the old file stays in your library folder. Neither
Whisparr nor Cove deletes it. If both files would have the same name, the new one has a code in
brackets, such as `Scene (38-100).mp4`. What to do depends on [When Whisparr replaces a
file](./settings#when-whisparr-replaces-a-file).

With **Keep both files**:

1. Open the scene, then its **File Info** tab.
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

## Linking

### A job says some files were not linked

| The job says                                                                                                                                        | What to do                                                                                                                                                                                                                                                                                                             |
| --------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Some files were not linked. Whisparr does not have their scenes.                                                                                    | Usually these are older scenes of a studio at **Monitor new releases**. To add them, select **Add my scenes**.                                                                                                                                                                                                         |
| Some files were not linked. Their videos have no ID from the metadata source Whisparr uses.                                                         | Add the StashDB or ThePornDB ID to each video. After a Cove scan, Cove then links the files by itself. Otherwise, run **Link my files** again.                                                                                                                                                                         |
| Nothing was linked: These folders are not in a Cove library path.                                                                                   | Add the folder that holds the files as a library path in Cove, then run the job again.                                                                                                                                                                                                                                 |
| Nothing under \<folder\> was linked: Whisparr has no file of the right size at … / Whisparr has a file of that size at more than one of the paths … | Cove could not find this library path in Whisparr. Enter its path under [Library paths](./settings#library-paths), then run the job again.                                                                                                                                                                             |
| Nothing under \<folder\> was linked: Cove could not read Whisparr's answer…                                                                         | Check that Whisparr is running, then run the job again.                                                                                                                                                                                                                                                                |
| Nothing under \<folder\> was linked: Cove has not scanned a video in that folder yet. …                                                             | Add one video to the folder and scan the library, then run the job again.                                                                                                                                                                                                                                              |
| Nothing under \<folder\> was linked: Cove cannot write inside that library path.                                                                    | See [The library write access check fails](#the-library-write-access-check-fails).                                                                                                                                                                                                                                     |
| Whisparr has no root folder for \<path\>. Add one in Whisparr's Settings → Media Management.                                                        | Add the root folder in Whisparr, then run the job again. To keep those files out of Whisparr, do nothing.                                                                                                                                                                                                              |
| Some files were not linked: they are on a different drive from the top of their library path. Nothing was copied.                                   | Cove keeps the second names in the top folder of the library path, and a second name works only on the same drive. Move the files to that drive.                                                                                                                                                                       |
| Some files were not linked: Whisparr has their scene under a different root folder from the files. Nothing was copied.                              | Check each path under [Library paths](./settings#library-paths), then run the job again.                                                                                                                                                                                                                               |
| No files were linked. Cove could not read Whisparr's root folders.                                                                                  | Check that Whisparr is running, then run the job again.                                                                                                                                                                                                                                                                |
| Cove could not list every performer in Whisparr. The next Link my files run tries again.                                                            | Your files are linked. To show the other performers in Whisparr, run **Link my files** again.                                                                                                                                                                                                                          |
| Some files were not linked: they are not on disk, or Cove cannot write to them.                                                                     | For files that are gone, go to **Settings → Operations → Maintenance** in Cove and, beside **Clean**, select **Run**. For the others, on Linux, Cove must be able to write a file to link it. This is usually a file that Whisparr downloaded as another user. Give both users a group with write access to the files. |
| Some files were not imported: Whisparr gave no quality for them.                                                                                    | Check that Whisparr is running and can open the files, then run the job again. For a `.webm` file, Whisparr also needs **Analyze video files** on, in **Settings → Media Management**.                                                                                                                                 |
| The result counts _refused by Whisparr_, _not confirmed by Whisparr_ or _not imported_.                                                             | Read the reason in Whisparr, under **System → Log Files**, then run the job again.                                                                                                                                                                                                                                     |

The job after a Cove scan has two more messages. See [Link new files after each Cove
scan](./linking#link-new-files-after-each-cove-scan).

### Linked and imported by Whisparr differ

Whisparr is still reading the scenes of the studio or performer. See [Starting the run that finishes
the job](./linking#starting-the-run-that-finishes-the-job).

### Whisparr shows the wrong quality for a linked file

**Analyze video files** is off in Whisparr's **Settings → Media Management**. Whisparr then shows a low
quality, such as WEBDL-480p, and can download the scene again. Turn the setting on before you link
files. For a file that is already linked, change its quality on the scene's page in Whisparr.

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

### Whisparr shows a scene as missing that Cove has

The file is not linked yet. Open the scene's **Whisparr** tab and select **Link my file**. To link new
files by themselves, turn on [Link new files after each Cove
scan](./linking#link-new-files-after-each-cove-scan).

### The Missing tab lists a scene Cove has

The video has no ID from the metadata source Whisparr uses. See [Videos with no ID from the
source](./missing#videos-with-no-id-from-the-source).

## The Whisparr button and the scene tab

### The Whisparr button or one of its items is unavailable

Open the button's menu to read the reason. **Try again** in the menu reads Whisparr again.

| What you see                                                                                                              | What to do                                                                                                                             |
| ------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.                                           | Connect Whisparr.                                                                                                                      |
| Whisparr Sync setup is not finished. The \<check\> check failed. …                                                        | See [A setup check fails](#a-setup-check-fails).                                                                                       |
| Cove could not reach Whisparr. Check that Whisparr is running.                                                            | See [A page says Cove could not reach Whisparr](#a-page-says-cove-could-not-reach-whisparr).                                           |
| Whisparr refused the API key. Copy the key from Whisparr's Settings → General into Settings → Extensions → Whisparr Sync. | Copy the key again.                                                                                                                    |
| Whisparr refused the request. The reason is in Whisparr's System → Log Files.                                             | Fix what the log says, then select **Try again**.                                                                                      |
| This studio has no StashDB ID. … / This studio has more than one StashDB ID. …                                            | See [Cove has no ID, or the wrong one, for an entity](#cove-has-no-id-or-the-wrong-one-for-an-entity).                                 |
| Cove could not read this studio from Whisparr.                                                                            | Select **Try again**.                                                                                                                  |
| Your Cove account does not have access to this studio.                                                                    | Ask an administrator for access.                                                                                                       |
| Your Cove account cannot read Whisparr status. It needs the Videos view permission.                                       | See [A page says your Cove account needs the Videos view permission](#a-page-says-your-cove-account-needs-the-videos-view-permission). |
| Your Cove account cannot change Whisparr. It needs permission to configure extensions.                                    | See [A page says your Cove account cannot change Whisparr](#a-page-says-your-cove-account-cannot-change-whisparr).                     |
| Cove is waiting for Whisparr.                                                                                             | Wait.                                                                                                                                  |

### An action is refused with a sentence under the control

The control stays available. Fix the cause, then try again.

| What you see                                                                                                                | What to do                                                                                              |
| --------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------- |
| Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.                                                 | Add one there.                                                                                          |
| \<profile\> is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.              | Choose another [Quality profile](./settings#quality-profile), then select **Save changes**.             |
| Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.                                             | Add one there.                                                                                          |
| Whisparr has no root folder for \<path\>. Add one in Whisparr's Settings → Media Management.                                | Add a root folder for the folder that holds the files.                                                  |
| Cove does not know this folder's path in Whisparr. Enter it under "Library paths" in Settings → Extensions → Whisparr Sync. | Enter the path under [Library paths](./settings#library-paths).                                         |
| Cove could not reach Whisparr. Check that Whisparr is running.                                                              | Start Whisparr, then reload the page. Whisparr can have made the change already.                        |
| Whisparr refused the change. The reason is in Whisparr's System → Log Files.                                                | Fix what the log says.                                                                                  |
| Cove could not finish the change. Try again.                                                                                | Try again. On a scene tab, Whisparr can have made the change already. The tab shows the state after it. |
| Whisparr accepted the change but does not show it yet. Reload the page.                                                     | Reload the page, then select **Link my files**, or **Monitor all scenes** again if you chose that.      |
| Whisparr does not monitor this studio now. Select the row again to monitor it.                                              | Monitoring was turned off in Whisparr after you opened the page. Select the row again.                  |
| This is no longer in Whisparr. Reload the page.                                                                             | Reload the page.                                                                                        |
| Whisparr's answer is too large for Cove to read.                                                                            | Make the change in Whisparr.                                                                            |
| Cove could not read which metadata source Whisparr uses.                                                                    | Finish Whisparr's first-time setup.                                                                     |
| Your Cove account does not have access to this studio. Nothing was changed.                                                 | Ask an administrator for access.                                                                        |

### Whisparr accepted a search that Cove could not confirm

The search can be running or finished. Before you search again, look in Whisparr under **System →
Tasks** for a running search, and under **Activity → Queue** and **Activity → History** for a
download. If there is nothing, select **Search** again.

### The scene tab shows a message

| What you see                                                                                       | What to do                                                                                                                                                                                    |
| -------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr does not have your file                                                                   | Select **Link my file**. See [When Whisparr does not have your file](./scenes#when-whisparr-does-not-have-your-file).                                                                         |
| Unable to import automatically                                                                     | Finish the import in Whisparr, under **Activity → Queue**.                                                                                                                                    |
| Import failed, Download failed or Download warning                                                 | Read the reason in Whisparr, under **Activity → Queue**.                                                                                                                                      |
| Whisparr Sync setup is not finished                                                                | The box names the check that failed. See [A setup check fails](#a-setup-check-fails).                                                                                                         |
| Cove could not check the Whisparr Sync setup                                                       | Reload the page.                                                                                                                                                                              |
| Whisparr is not connected                                                                          | Connect it in **Settings → Extensions → Whisparr Sync**.                                                                                                                                      |
| Cove could not reach Whisparr                                                                      | Check that Whisparr is running, then select **Try again**.                                                                                                                                    |
| Whisparr refused the API key                                                                       | Copy the key from Whisparr's **Settings → General** into **Settings → Extensions → Whisparr Sync**.                                                                                           |
| Whisparr refused the request                                                                       | Read the reason in Whisparr, under **System → Log Files**.                                                                                                                                    |
| Cove could not read this again                                                                     | The values can be out of date. Select **Try again**.                                                                                                                                          |
| Cove could not read the quality profile from Whisparr, or this scene from Whisparr                 | Select **Try again**.                                                                                                                                                                         |
| This video has no StashDB ID                                                                       | Add the ID under **Remote IDs** on the video's **Edit** tab.                                                                                                                                  |
| This video has more than one StashDB ID                                                            | Remove the wrong IDs there.                                                                                                                                                                   |
| Whisparr does not have this scene. Add it to monitor it or to search for it.                       | Select **Add to Whisparr**.                                                                                                                                                                   |
| This scene is on Whisparr's exclusion list. Remove the exclusion to add, monitor or search for it. | Select **Remove exclusion**.                                                                                                                                                                  |
| Checking the Whisparr Sync setup / Cove is waiting for Whisparr.                                   | Wait.                                                                                                                                                                                         |
| Your Cove account does not have access to this scene                                               | Ask an administrator for access.                                                                                                                                                              |
| Your Cove account cannot read Whisparr status / cannot change Whisparr                             | See [the Videos view permission](#a-page-says-your-cove-account-needs-the-videos-view-permission) and [permission to change Whisparr](#a-page-says-your-cove-account-cannot-change-whisparr). |

### The scene tab has no Search or no Exclude button

- **No Search.** The scene is already in Whisparr's download queue, is not in Whisparr yet, or is
  excluded.
- **No Exclude.** The scene is excluded already.
- **No buttons.** Cove could not read the scene from Whisparr, or your Cove account cannot change
  Whisparr.

### Whisparr does not replace a file with a better one

The scene's quality profile does not allow upgrades, or the file already has the quality shown as
**Upgrades until** on the scene's **Whisparr** tab. Change the profile in Whisparr, under **Settings →
Profiles**.

### Search finds nothing

Check in Whisparr that an indexer is set up, and read the result of the search there. Cove does not
know why a search found nothing.

### Cove has no ID, or the wrong one, for an entity

Whisparr finds a studio, performer or scene by its ID from one metadata source, StashDB or ThePornDB.
An ID from the other source does not count. The IDs are under **Remote IDs**, in the **Edit** dialog of
a studio or performer, or on the **Edit** tab of a video.

- **No ID.** Add the ID from the source Whisparr uses.
- **More than one ID.** Remove the wrong ones.
- **A wrong ID.** The Missing tab can say _StashDB has no scenes for this studio. Check the ID under
  "Remote IDs" in its Edit dialog._ Correct the ID, then select **Refresh**.

## The Missing tab

### A studio's Missing tab shows nothing

If it is a parent studio, open the page of a sub-studio. Whisparr files each scene under one studio, so
the parent studio does not have the scenes of its sub-studios. Cove's **Include sub-studio content**
does not change this tab.

If it is not a parent studio, its ID can be wrong. Correct it under **Remote IDs** in the **Edit**
dialog, then select **Refresh**.

### The Missing tab shows a message instead of scenes

A performer's page says "this performer" where these say "this studio".

![The Missing tab showing a message in place of scenes: Whisparr does not have this studio.](./img/missing-not-in-whisparr.jpg)

| What you see                                                                                                    | What to do                                                                                                                             |
| --------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------- |
| Any message that ends with _Select Refresh to try again._                                                       | Select **Refresh**. If the message stays, check that Whisparr is running and that StashDB answers.                                     |
| Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.                                 | Connect Whisparr.                                                                                                                      |
| Your Cove account cannot read this list. It needs the Videos view permission.                                   | See [A page says your Cove account needs the Videos view permission](#a-page-says-your-cove-account-needs-the-videos-view-permission). |
| Add StashDB in Settings → Data Sources & Data → Metadata Servers.                                               | Add the metadata server there.                                                                                                         |
| StashDB refused Cove's API key. Check it in Settings → Data Sources & Data → Metadata Servers.                  | Correct the key there, then select **Refresh**.                                                                                        |
| Cove has no StashDB ID for this studio. Add it under "Remote IDs" in its Edit dialog.                           | Add the ID.                                                                                                                            |
| This studio has more than one StashDB ID. Remove the wrong ones under "Remote IDs" in the studio's Edit dialog. | Remove the wrong IDs, then select **Refresh**.                                                                                         |
| Whisparr does not have this studio. Add it to see which of its scenes you do not have.                          | Select **Add to Whisparr…**. See [An entity Whisparr does not have yet](./missing#an-entity-whisparr-does-not-have-yet).               |
| A message under **Add to Whisparr…** or **Add all scenes to Whisparr**                                          | See [An action is refused with a sentence under the control](#an-action-is-refused-with-a-sentence-under-the-control).                 |
| Whisparr accepted the change, but Cove could not confirm it. Reload the page.                                   | Reload the page. If Whisparr has the studio, select **Link my files** in the Whisparr button's menu.                                   |
| Whisparr is adding scenes. … / … It can still be adding scenes. This list updates by itself.                    | Wait.                                                                                                                                  |
| Whisparr has not added the scenes StashDB has for this studio yet. Select Refresh later.                        | Select **Refresh** later.                                                                                                              |
| This list is incomplete. … / This list can be incomplete. …                                                     | Select **Add all scenes to Whisparr**. See [When the list is incomplete](./missing#when-the-list-is-incomplete).                       |
| Whisparr lists more scenes for this studio than Cove can read, so Cove cannot show which are missing.           | Open the studio in Whisparr to see its scenes. Cove reads at most 100,000 scenes for one studio or performer.                          |
| 40 of your 153 videos have no StashDB ID. …                                                                     | See [Videos with no ID from the source](./missing#videos-with-no-id-from-the-source).                                                  |
| Whisparr monitors only new releases for this studio. …                                                          | See [Older scenes of a studio do not appear](#older-scenes-of-a-studio-do-not-appear).                                                 |
| No titles match that search. / No scenes match these filters.                                                   | Select **Clear search** or **Clear filters**.                                                                                          |
| StashDB has no scenes for this studio. Check the ID under "Remote IDs" in its Edit dialog.                      | See [A studio's Missing tab shows nothing](#a-studios-missing-tab-shows-nothing).                                                      |
| You own every scene Whisparr has for this studio.                                                               | Nothing. Whisparr can have fewer scenes than StashDB.                                                                                  |
| You own every scene Whisparr has for this studio, except the ones on its Import List Exclusions.                | Nothing. To list an excluded scene, remove its exclusion in Whisparr.                                                                  |
| You own every scene StashDB has for this studio.                                                                | Nothing.                                                                                                                               |

### A filter you expected is not there

**Filters** leaves out a filter with nothing to choose. For example, there is no **Tag** filter when no
missing scene has a tag, and no **Status** filter when every missing scene has the same status.

## Exclusions

### Older scenes of a studio do not appear

At **Monitor new releases**, Whisparr puts the studio's older scenes on its exclusion list. They stay
there when you change to **Monitor all scenes**. To get them:

1. On the studio's page, select the Whisparr button.
2. Select **Monitor all scenes**, then select **Monitor all scenes** in the confirmation.
3. In Whisparr, go to **Settings → Import Lists → Import List Exclusions** and remove the studio's
   scenes.
4. In Whisparr, open the studio and select **Refresh & Scan**.
5. Back on the Missing tab, select **Refresh**.

### The Missing tab count stops short of the source's count

Whisparr does not add a scene on its Import List Exclusions, so it can have fewer scenes than the
metadata source. The line above the cards then says, for example, _Whisparr has 1,204 of about 1,205
scenes for this studio. It does not add scenes that are on its Import List Exclusions._

### A scene cannot be added, monitored or searched

The scene is on Whisparr's exclusion list. Select **Remove exclusion** on the scene's **Whisparr** tab,
or in the videos selection bar for several scenes. For a scene on the Missing tab, remove the exclusion
in Whisparr, under **Settings → Import Lists → Import List Exclusions**.

## Monitoring

### Unmonitor did not stop a download

**Unmonitor** on a studio or performer stops new scenes only. A scene that is already monitored can
still download. To stop those too, open the **Missing** tab and select **Unmonitor all listed**. See
[Mark the whole list at once](./missing#mark-the-whole-list-at-once).

### A selection is refused

A selection takes at most 1,000 studios, performers or scenes, and 100 scenes for **Search**. Select
fewer, then repeat for the rest.
