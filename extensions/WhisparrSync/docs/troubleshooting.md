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

| The page says                                                                                                                                                                             | What it means                                                                                                                         |
| ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------- |
| Enter the full Whisparr address, with http:// or https://.                                                                                                                                | The address has no `http://` or `https://` in front, so nothing was tried.                                                            |
| Cove could not reach Whisparr at \<address\>…                                                                                                                                             | The request left Cove and got no answer. Check the address and port, and that Whisparr is running. In Docker, do not use `localhost`. |
| Whisparr refused the API key…                                                                                                                                                             | Something answered and refused the key. Check the key, not the address.                                                               |
| \<address\> is not the Whisparr API…                                                                                                                                                      | Something is at that address, but it is not Whisparr's API.                                                                           |
| That address is \<app\> \<version\>. Enter the Whisparr v5 address. / That address is Whisparr \<version\>. Whisparr Sync needs Whisparr v5. Enter the address of a Whisparr v5 instance. | Whisparr's API answered on a version this extension does not manage, or another \*arr application answered in its place.              |

The address is the one Cove reaches Whisparr on, which is not always the one your browser uses. If
Cove runs in a container, that is usually the container name and port rather than `localhost`.

If the address sends Cove on to another server or port, Cove does not follow it, because the API key
would go there too. Enter the address Whisparr itself answers on.

### Whisparr v2 or v3 is refused

Whisparr Sync works with Whisparr v5 only. The test and the **Whisparr connection** check refuse any
other version. Whisparr v5 has no release channel yet, so use a develop build.

### A page says Cove could not reach Whisparr

No answer came from Whisparr. Check that Whisparr is running. Each surface says this in its own
words:

- The Whisparr button on a studio or performer page: _Cove could not reach Whisparr. Check that
  Whisparr is running._ Cove asks again by itself for some minutes, and the button returns when
  Whisparr answers. To ask now, select the button, then select **Try again**.
- The library card badges: _Cove could not reach Whisparr. Check that Whisparr is running._ Select
  **Try again** in the count row above the cards to read the setup and the cards again.
- The Missing tab: _Cove could not read the scenes Whisparr has for this studio. Select Refresh to
  try again._ Select **Refresh**.
- A scene's **Whisparr** tab: _Cove could not reach Whisparr. Check that Whisparr is running._
  Select **Try again** to read the scene and the setup again.
- The **Whisparr Sync** widget on Cove's dashboard: the **Queue** row reads **Could not read**. Cove
  asks again by itself for some minutes.
- The **Messages from Whisparr** section of the settings tab: _Cove could not read the messages
  from Whisparr._ Select **Try again** beside it.

When a **Try again** finds Whisparr still not running, Cove keeps that result for 10 seconds, and
every read in that time is answered from it. Start Whisparr, wait 10 seconds, then try again.

### A job ends with Whisparr stopped answering

Whisparr stopped answering while a job was running, for example because it restarted. After three
requests in a row get no answer, the job sends Whisparr nothing more. **Sync library to Whisparr**
first asks Whisparr whether it already holds each scene. It does not count that request. If that
request gets no answer, the job sends the add, and it counts the add. The job ends as failed, with
the reason _Whisparr stopped answering, so nothing more was sent to it. Start Whisparr, then run
this again._ Its result in **Settings → Operations → Jobs** says what it did before that, such as
_120 scenes added, 3 failed, then Whisparr stopped answering._ The scenes it did not reach are not
counted.

Start Whisparr, then run the job again. A scene already in Whisparr is not added twice. A scene
counted as failed got no answer, so Whisparr may have taken it anyway. The next run finds it there.

This applies to **Sync library to Whisparr**, **Add my scenes**, **Link my files**, a selection's
job, and **Monitor all listed** and **Unmonitor all listed**.

### A page says your Cove account needs the Videos view permission

Your Cove role does not hold the **Videos** view permission (`videos.read`), which every Whisparr
status read needs. Ask an administrator to add it to your role. Reading again needs the same
permission, so no surface offers **Try again** or **Refresh** for it. Each surface says this in its
own words:

- The Whisparr button on a studio or performer page, the count row above the library cards, and a
  scene's **Whisparr** tab: _Your Cove account cannot read Whisparr status. It needs the Videos view
  permission._
- The Missing tab: _Your Cove account cannot read this list. It needs the Videos view permission._
  The tab shows no search, filters or buttons.
- The setup section of the settings tab, and every action that changes Whisparr: _Your Cove account
  cannot read the Whisparr Sync setup. It needs the Videos view permission._ The action stays
  unavailable. The setup section shows no **Check again**.

### A page says your Cove account cannot change Whisparr

Your Cove role does not hold permission to configure extensions (`extensions.configure`), which
every action that changes Whisparr needs. No default Viewer or Member role holds it. The Whisparr
button on a studio or performer page, the Missing tab and a scene's **Whisparr** tab still show what
Whisparr has, with the sentence _Your Cove account cannot change Whisparr. It needs permission to
configure extensions._ Every control that would change Whisparr is unavailable, and the scene's tab
shows no buttons at all. Ask an administrator to add the permission to your role, then reload the
page.

## Setup checks

### A setup check fails

While a check fails, every action that changes Whisparr is unavailable, except the buttons that fix the
setup itself. The setup steps at the top
of the settings tab list each failed check and say what to change. After you change something,
select **Check again**.

| Check                | How to fix a failure                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| -------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr connection  | In the first setup step, correct the address or the key, then select **Save changes**. [Test connection fails](#test-connection-fails) explains each answer.                                                                                                                                                                                                                                                                                                                                                                  |
| Metadata source      | Whisparr asks for the source during its first-time setup. Finish that setup in Whisparr.                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| Cove metadata server | This check only warns, but Cove holds Whisparr's imports until it passes, so no scene arrives without its details. In Cove, go to **Settings → Data Sources & Data → Metadata Servers** and add the server with its API key. Cove imports the held files within 15 minutes. Without the server, the Missing tab cannot list scenes either.                                                                                                                                                                                    |
| Root folder          | When Whisparr has no root folder, add one in Whisparr's **Settings → Media Management**, in **Root Folders**. When a root folder matches no Cove library path, add the folder that holds it as a library path in Cove, or remove the root folder from Whisparr. If Cove cannot work out the path Whisparr uses, enter it under [Folder paths in Whisparr](./settings#folder-paths-in-whisparr). A library path Cove has scanned no video in yet gives Cove nothing to compare with: add one video to it and scan the library. |
| File renaming        | Select **Turn it off** on the check. If Whisparr refuses, go to its **Settings → Media Management** and select **Show Advanced**. In **File Management**, turn **Automatically Rename Folders and Files** off, then save. With it on, Whisparr moves the files Cove gives it out of the folders Cove made for them. If the check only warns, see [File renaming warns while Renamer is on](#file-renaming-warns-while-renamer-is-on).                                                                                         |
| Hard links           | Select **Turn it on** on the check. If Whisparr refuses, go to its **Settings → Media Management**. In **Importing**, turn **Use Hardlinks instead of Copy** on, then save. With it off, Whisparr copies every file in full and your library uses twice the disk.                                                                                                                                                                                                                                                             |
| Library write access | See [The library write access check fails](#the-library-write-access-check-fails).                                                                                                                                                                                                                                                                                                                                                                                                                                            |
| Import webhook       | In the second setup step, select **Connect Whisparr to Cove**.                                                                                                                                                                                                                                                                                                                                                                                                                                                                |
| Monitor New Items    | This check only warns. In Whisparr, go to **Settings → General** and turn **Monitor New Items** on, then save. With it off, Whisparr adds the new scenes it finds for a studio or performer you monitor, but does not monitor them, so it does not download them.                                                                                                                                                                                                                                                             |

When Cove cannot read a Whisparr setting, the check fails or warns, and says so. Cove does not assume
a value. Check that Whisparr is running, then select **Check again**.

### File renaming warns while Renamer is on

Renamer names your files, so Cove turns Whisparr's **Rename Movies** and **Rename Scenes** off. The
warning means they are still on: Whisparr did not answer, or did not accept the change. It blocks
nothing. Until it is gone, new downloads arrive under Whisparr's name.

1. Select **Check again**. Cove tries the change again.
2. If the warning stays, in Whisparr go to **Settings → Media Management**. In **Movie Naming**, turn
   **Rename Movies** and **Rename Scenes** off, then save.
3. If Whisparr does not save, it marks a naming format that it no longer accepts. Correct that format,
   then save again.

### A scene shows an extra file after a rename in Whisparr

**Rename Files** or **Preview Rename** was used on a scene that Cove linked. See
[Do not rename linked scenes in Whisparr](./linking#do-not-rename-linked-scenes-in-whisparr).

### The library write access check fails

The check names the library path. Cove either could not write in it, or could not give a file a
second name there.

- **Cove cannot write in the folder.** Give the user that Cove runs as write access to the library
  path. If Cove runs in Docker, see [Give Cove's container write access](#give-coves-container-write-access).
- **The storage refuses a second name.** Hard links work only on storage that supports them. Drives
  formatted as FAT32 or exFAT do not, and some network shares do not. Move the library to storage
  that supports hard links.

#### Give Cove's container write access

Cove's Docker image runs as user and group `1655`, and does not read `PUID` or `PGID`. Run it as the
user that owns your library instead, which is normally the user Whisparr runs as:

1. In Cove's container settings, make sure the library mount does not end in `:ro`, which makes it
   read-only.
2. Find the user and group that own the library: run `ls -ln` on the folder that holds it. The third
   and fourth columns are the two numbers.
3. Stop Cove, then make those numbers the owner of the folders you mount at `/config`, `/generated`,
   `/cache` and `/backups`. For example: `sudo chown -R 1000:1000 ./cove/config`.
4. In Cove's service in the compose file, add the same numbers: `user: "1000:1000"`.
5. Start Cove, then select **Check again**.

### A control or a job says Whisparr Sync setup is not finished

A control that changes Whisparr reads _Whisparr Sync setup is not finished. The \<check\> check
failed. Finish the setup in Settings → Extensions → Whisparr Sync._ While the connection check fails,
it reads _Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync._ instead. Fix that
check, as [A setup check fails](#a-setup-check-fails) describes.

A job that you start, or that starts when you turn monitoring on, checks the setup again when it
begins, because Whisparr's settings can change after you start it. If a check fails then, the job sends
nothing to Whisparr, builds no folder and makes no link. Its result in **Settings → Operations → Jobs** names the
check, for example: _Nothing was changed. Whisparr Sync setup is not finished. The Hard links check
failed. Finish the setup in Settings → Extensions → Whisparr Sync._

A selection job checks again before it links files. It has already applied the monitoring by then,
so it links nothing and keeps the monitoring it applied. Its result does not name the check. See
[A job result does not say whether files were linked](#a-job-result-does-not-say-whether-files-were-linked).

If you save a different Whisparr address while an action is starting, the action stops instead of
reaching a Whisparr that was not checked. A job then reads _The Whisparr address changed after its
setup checks passed, so nothing more was sent to Whisparr. Try again._ Start it again.

## Import webhook

### Whisparr cannot reach Cove

After **Connect Whisparr to Cove**, the page says _Whisparr could not reach Cove at these
addresses:_ and lists each address Whisparr tried, with the reason:

| Reason                                                   | What it means                                                                                                                      |
| -------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------- |
| the connection was refused                               | Whisparr reached the computer, but nothing answered on that port. From inside a container, `localhost` is the container itself.    |
| no answer                                                | Whisparr got no answer from that address in time. The address is on a network Whisparr cannot reach, or a firewall drops the call. |
| not a full address with http:// or https:// at the start | The address you entered is not a full URL, so Whisparr tested nothing. Enter it as `http://192.168.1.10:5073`.                     |
| Other words                                              | Whisparr's own answer, such as an HTTP error from something other than Cove at that address.                                       |

To give Whisparr an address yourself:

1. Find the address of the computer Cove runs on, as Whisparr sees it. On your local network, this
   is often an IP address such as `192.168.1.10`. If Cove and Whisparr run in containers on the same
   Docker network, Cove's container name works too, such as `http://cove:5073`.
2. In **Address Whisparr can reach Cove at**, enter the address with Cove's port, such as
   `http://192.168.1.10:5073`.
3. Select **Try this address**.

While Cove's sign-in is off, do not use `host.docker.internal`. See
[Connecting signs you out](#connecting-signs-you-out).

Cove's container can get a new IP address when it restarts. Soon after Cove starts, it checks the
address Whisparr has. If that IP address is no longer Cove's, and Whisparr cannot reach it, Cove gives
Whisparr the new one. It does not change an address that is a name.

If Whisparr still cannot reach Cove, add the webhook yourself. Open **Add the webhook in Whisparr
yourself** and follow the steps there. See [Import webhook](./settings#import-webhook).

### Whisparr refuses the registration

The page says _Whisparr refused the webhook. Whisparr said:_ followed by Whisparr's answer.
Whisparr reached the address, but did not save the webhook. Correct what Whisparr names, then
select **Try this address** again. If Whisparr already has the webhook, the field is in the
**Import webhook** row under **Options**.

### Connecting signs you out

The page warns, directly above **Connect** in the first setup step and above **Connect Whisparr to
Cove** in the second, when this can happen: _Connecting
Whisparr to Cove can turn on Cove's sign-in. Cove then asks you to sign in, or to set a password if
you have none._ Whisparr tests each address by calling it. While sign-in is off, Cove trusts a call to
`localhost`, to an IP address on your network, such as `192.168.1.10`, or to a name with no dot in
it, such as a container name. A call to any other name, such as `host.docker.internal`, can make
Cove turn sign-in on and refuse the call, so the connection fails too.

To avoid this, use an IP address on your network. If it has happened, sign in with your Cove owner
account, then select **Connect Whisparr to Cove** again. If the owner account has no password yet,
Cove shows **Owner setup** instead. Enter a username and a password, select **Set owner sign-in**,
then select **Connect Whisparr to Cove** again.

### The status line says no import has reached Cove

_Import webhook registered. No import yet._ is what a wrong webhook URL looks like. Whisparr's
**Test** of the connection is not an import and does not count. If Whisparr has imported something
since you registered, open **Import webhook** under **Options**, check **Address Whisparr can
reach Cove at** and select **Try this address**.

### The page says the webhook secret is in the URL

The note reads _The webhook secret is in the URL, where proxies can log it._ Deliveries carry
the webhook secret in the URL, where proxies and load balancers record it. Under **Options →
Import webhook**, select **Try this address** to move the secret into a request header. The note
clears itself once a delivery arrives that way.

## Imports

### A download does not appear in Cove

Whisparr calls Cove's import webhook when it finishes an import, and Cove imports the file into
your library. Check these in order:

1. The **Import webhook** check passes. If not, select **Connect Whisparr to Cove**.
2. Whisparr has finished. A scene's **Whisparr** tab, or the line on a Missing tab card, reads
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

The block has one group for each Whisparr root folder with a file that did not arrive, headed
_Under \<root folder\>_ with the number of files beside it. The group headed _Not under a Whisparr
root folder_ lists the files no root folder is at fault for. Each group shows the newest three
files, and under each file the reason:

| The page says                                                                                                                                                        | What to do                                                                                                                                                                             |
| -------------------------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| No Cove library path holds this file. Add its folder in Settings → Library → Paths & Storage.                                                                        | Add the folder Whisparr imported into as a Cove library path, with the same folders below it as Whisparr's root folder.                                                                |
| This file is under more than one library path. Cove did not import it. Change the library paths in Settings → Library → Paths & Storage so that they do not overlap. | Two of your library paths hold a file at this name. Remove the library path that sits inside another one, or the extra copy.                                                           |
| Cove could not import this file. The reason is in Settings → System Info → Logs.                                                                                     | Cove's log names the reason.                                                                                                                                                           |
| Cove could not move this file into your library. It is still where Whisparr put it.                                                                                  | See [A file Cove did not put there](#a-file-cove-did-not-put-there).                                                                                                                   |
| Whisparr imported this file outside its root folders. Add its folder as a root folder in Whisparr's Settings → Media Management.                                     | In Whisparr, go to **Settings → Media Management**, select **Add Root Folder** and add the folder that holds the file.                                                                 |
| Cove could not read any root folder from Whisparr when this file arrived.                                                                                            | Fix what the **Root folder** row of the setup check reports, then select **Check again**. Whisparr needs at least one root folder. Then run a library scan in Cove to import the file. |
| Cove had no library path when this file arrived.                                                                                                                     | Add a library path in Cove's settings, then run a library scan in Cove to import the file.                                                                                             |
| Cove's import was not available when this file arrived.                                                                                                              | The file is already in your library path. Run a library scan in Cove to import it.                                                                                                     |
| More than one Cove video has this scene's ID. Select those videos on the Videos page and select Merge.                                                               | Merge the duplicate videos in Cove.                                                                                                                                                    |
| Cove could not tell which scene this file belongs to. Cove did not import it.                                                                                        | Cove matches the file to a scene by its StashDB or ThePornDB ID. Check that the scene has an ID in Whisparr, and that a Cove video has the same ID.                                    |
| Cove has this file on a different video from the one with this scene's ID. If they are the same scene, select both on the Videos page and select Merge.              | Merge the two videos in Cove. If they are different scenes, correct the ID on the video that has the wrong one.                                                                        |

A file leaves the block by itself in two cases:

- Whisparr delivers the file again and Cove imports it.
- Cove imports any later file from the same root folder. That clears the root folder's whole line.

A file a library scan imports stays listed. So do the three reasons about setup - no root folder
from Whisparr, no library path, and import not available - after you fix the setup, because the
fix imports no file. Select **Try again** on each file, or import the files yourself and select
**Dismiss all**. See [Try a file again](./settings#try-a-file-again).

A group shows only its newest three files. When those leave the block, the group still counts the
older files it no longer lists.

A separate line counts the files Cove's regular catch-up could not import and has moved past, such
as _Cove did not import 2 earlier files from Whisparr. They are not shown here, and Cove does not
try them again. Last one: 3 hours ago._ No later import clears that count.

**Dismiss all** asks you to confirm, then clears every line and the count. It imports nothing and
tries nothing again. Select it once you have fixed the cause, or have imported the files yourself.

### A file Cove did not put there

A run's closing line sometimes says: _Some files in the folders Whisparr was given were not put
there by Cove, so they were left alone._ The settings tab reports the same file as _Cove could not
move this file into your library. It is still where Whisparr put it._

That is a file Whisparr downloaded into one of the `.wsync` folders Cove keeps for it, and Cove
could not place in your library. It is still where Whisparr put it. Cove never removes it, however
long it sits there, and never removes anything else it did not write. Move it into your library
yourself, and Cove's next scan picks it up.

### The old file stays after an upgrade

This happens to a file that Cove linked. When Whisparr replaces it with a better one, Whisparr
deletes only its own name for the old file in the `.wsync` folder. The old file stays in your library
folder. Neither Whisparr nor Cove deletes it, and a Cove scan does not remove it from Cove. What to
do depends on the choice under
[When Whisparr replaces a file](./settings#when-whisparr-replaces-a-file).

If Whisparr gave the new file the same name as the old file, Cove added a code in brackets to the
end of the new file's name, such as `Scene (38-100).mp4`. The file without the code is the old
file.

With **Keep both files**, the scene still holds the old file:

1. Open the scene, then its **File Info** tab.
2. On the new file, select **Set as primary**. Cove opens the **Set primary video file** dialog.
3. To compare the two files first, select **Compare with primary**. Close the comparison to go
   back to the dialog.
4. Select **Set as primary**. Cove now plays the new file.
5. On the old file, select **Delete video file**.
6. Select **Delete from disk**. Cove shows this button only to an account that may delete video
   files. **Remove record** removes the old file from Cove and keeps it on disk.

If the scene has timed content, such as segments or clip videos, and the two files do not have the
same timeline, the dialog does not show **Set as primary** in step 4. It shows **Use automated
matching** and **Remove all timed content**. Select one and follow the steps in the dialog.

With **Keep only the new file**, no scene holds the old file, so Cove shows no control for it:

1. Delete the old file from your library folder yourself.
2. In Cove, go to **Settings → Operations → Maintenance**. Beside **Clean**, select **Run**. Clean
   removes Cove's record of the old file.

Delete the file before you run Clean. Clean removes the record even while the file is still on
disk. A scan skips a folder that did not change, so Cove does not add the file again at once. Cove
adds it as a separate video when something in its folder changes, or when you scan with **Force
rescan (ignore mtime)**. To remove that video, delete it in Cove together with its file.

## Linking

### A job says some files were not linked

The job that **Link my files**, **Link my file** or a library sync starts names each kind of file it left out.
So does the job that links new files after a Cove scan. That job also has two lines of its own, which
[Link new files after each Cove scan](./linking#link-new-files-after-each-cove-scan) explains.

| The job says                                                                                                                      | What to do                                                                                                                                                                                                                                                                                                                                                              |
| --------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Some files were not linked. Whisparr does not have their scenes.                                                                  | Usually a scene the scope you chose leaves out, such as an older scene under **Monitor new releases**. Cove does not add the scene, so your choice stands.                                                                                                                                                                                                              |
| Some files were not linked. Their videos have no ID from the metadata source Whisparr uses.                                       | After a Cove scan, the line covers one or more new files. Identify their videos in Cove, and Cove links the files by itself. After **Link my files**, give each video a StashDB or ThePornDB ID in Cove, whichever one Whisparr uses, and run **Link my files** again.                                                                                                  |
| Nothing was linked: These folders are not in a Cove library path.                                                                 | The files are outside every Cove library path. Where the job linked other files, the line starts _Some folders were not linked_ instead. Add the folder that holds those files as a library path in Cove, and run **Link my files** again.                                                                                                                              |
| Nothing under \<folder\> was linked: …                                                                                            | Cove could not match this library path to a folder in Whisparr. Where the line says _Cove could not read Whisparr's answer_, check that Whisparr is running, then run **Link my files** again. Otherwise enter the folder's path under [Folder paths in Whisparr](./settings#folder-paths-in-whisparr), or add the folder as a root folder in Whisparr, then run again. |
| Some files were not linked: they are on a different drive from the studio's or performer's folder. Nothing was copied.            | Whisparr has one folder per studio, performer or scene, and a folder is on one drive. Cove registers a studio on the drive most of its files are on, and leaves the files on the other drive where they are.                                                                                                                                                            |
| Some files were not linked: Whisparr has their scene under a different root folder from the files. Nothing was copied.            | Whisparr copies a file it imports across two root folders, so Cove leaves the file out rather than make a second copy. Check that each Cove library path is matched to the right Whisparr root folder under [Folder paths in Whisparr](./settings#folder-paths-in-whisparr), then run **Link my files** again.                                                          |
| No files were linked: Whisparr has no root folder, so Cove could not check whether an import would copy the data.                 | Whisparr gave Cove no root folder, or Cove could not read them. Add a root folder in Whisparr's **Settings → Media Management**, in **Root Folders**, or check that Whisparr is reachable, then run **Link my files** again.                                                                                                                                            |
| Some files were not linked: Cove could not create a hard link to them. Give the account Cove runs as write access to those files. | See the Linux paragraph under this table.                                                                                                                                                                                                                                                                                                                               |
| Some files were not imported: Whisparr gave no quality for them.                                                                  | Whisparr did not answer, or it has no quality for these files. Check that Whisparr is running and can open the files, then run **Link my files** again. For a `.webm` file, Whisparr also needs **Analyze video files** on, in **Settings → Media Management**.                                                                                                         |
| Nothing under \<folder\> was linked: Cove cannot write inside that library path.                                                  | Give Cove write access to that library path. See [The library write access check fails](#the-library-write-access-check-fails).                                                                                                                                                                                                                                         |

**On Linux, Cove also has to be able to write the file it is linking.** The kernel refuses a second
name for a file the linking user neither owns nor may write. Your own library files are Cove's to
write, so this does not touch them. A file Whisparr downloaded belongs to Whisparr's user, which is
the ordinary arrangement when Cove and Whisparr run in separate containers, and Cove can only give
it a second name if the two share a user or a group with write access to it. Sharing the folder is
not enough.

### Linked and imported by Whisparr differ

Whisparr has not finished reading the studio's or performer's catalog, so it does not have some of
the scenes Cove linked files for yet. A library sync does not wait for that read. See
[What a run tells you](./linking#what-a-run-tells-you), then
[Starting the run that finishes the job](./linking#starting-the-run-that-finishes-the-job).

### Whisparr shows the wrong quality for a linked file

Whisparr opens each linked file to read its quality. If **Analyze video files** is off in Whisparr's
**Settings → Media Management**, it shows a low quality such as WEBDL-480p for most files, and may
download them again. Turn the setting on before you link files. To correct a file that is already
linked, change its quality on the scene's page in Whisparr.

### Whisparr cannot import an upgrade of a linked file

Whisparr's queue says _Access to the path … is denied_ and names a folder in `.wsync`. Cove and
Whisparr run as different users, and Whisparr's user cannot write in that folder.

Cove gives each new folder in `.wsync` the same permissions as the library path. Give both users a
group that can write in the library path, and set the folders so that new ones keep that group. On
Linux:

```bash
chgrp -R media /path/to/library
chmod -R g+rwX /path/to/library
find /path/to/library -type d -exec chmod g+s {} +
```

Replace `media` with your group. Whisparr imports the download the next time it checks its queue.

### Whisparr shows a scene as missing that Cove has

A file you add to Cove is not linked until a run reaches it. Until then, Whisparr shows that scene as
missing, and a monitored missing scene downloads again. Open the scene's **Whisparr** tab and select
**Link my file**. See
[When Whisparr does not have your file](./scenes#when-whisparr-does-not-have-your-file).

To link new files by themselves from now on, turn on
[Link new files after each Cove scan](./linking#link-new-files-after-each-cove-scan).

### The Missing tab lists a scene Cove has

The tab judges what you own by the identifier your Cove videos carry from the metadata source
Whisparr uses. A video with no such identifier, or with one from the other source only, reads as
missing. A line above the cards counts these videos and links to them. Add their IDs as
[Videos with no ID from the source](./missing#videos-with-no-id-from-the-source) describes.

### A job result does not say whether files were linked

Monitoring a selection also links the files you own for every entity in it. Cove computes the job's
result line from the per-entity counts alone, so the line about the linking step never reaches it.
An entity Whisparr now monitors counts as succeeded whether or not its files were linked. To see
whether linking happens, run **Link my files** on one entity from its own menu, which shows the
result line when the job ends.

## The Whisparr button and the scene tab

### The Whisparr button or one of its items is unavailable

Cove shows one reason, not several. Open the button's menu to read it.

| What you see                                                                                                                     | What it means                                                                                                                                                                                                                             |
| -------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| A sentence naming a setup check that failed.                                                                                     | See [A setup check fails](#a-setup-check-fails).                                                                                                                                                                                          |
| This studio has no StashDB ID. Whisparr finds studios only by StashDB ID. Add it under "Remote IDs" in the studio's Edit dialog. | The button is named **Whisparr: No usable ID**. See [Cove has no ID, or the wrong one, for an entity](#cove-has-no-id-or-the-wrong-one-for-an-entity).                                                                                    |
| This studio has more than one StashDB ID. Remove the wrong ones under "Remote IDs" in the studio's Edit dialog.                  | Cove has two IDs from the source Whisparr uses naming different entities, so neither can be chosen.                                                                                                                                       |
| Your Cove account does not have access to this studio.                                                                           | Your Cove account has no access to this entity, so nothing was sent to Whisparr for it.                                                                                                                                                   |
| Cove could not reach Whisparr. Check that Whisparr is running.                                                                   | See [A page says Cove could not reach Whisparr](#a-page-says-cove-could-not-reach-whisparr).                                                                                                                                              |
| Cove could not read this studio from Whisparr.                                                                                   | Cove's own read failed, so it is not known whether Whisparr was asked. The button is named **Whisparr: Unknown** rather than unmonitored, because not knowing is a different fact from Whisparr monitoring nothing. Select **Try again**. |
| Your Cove account cannot read Whisparr status. It needs the Videos view permission.                                              | Your Cove role does not hold the **Videos** view permission (`videos.read`), which every Whisparr status read needs, so reading again would be refused too. Ask an administrator to add it to your role.                                  |
| Your Cove account cannot change Whisparr. It needs permission to configure extensions.                                           | On every row. See [A page says your Cove account cannot change Whisparr](#a-page-says-your-cove-account-cannot-change-whisparr).                                                                                                          |
| Cove is waiting for Whisparr.                                                                                                    | A request is still on its way. Every row is unavailable until it settles.                                                                                                                                                                 |
| Whisparr does not monitor this studio.                                                                                           | On **Unmonitor**, while Whisparr does not monitor the entity.                                                                                                                                                                             |

The second to the seventh are read when the page opens. For the second to the fourth and the
seventh, the menu opens with only the reason and no rows. For the fifth and the sixth, it offers only
**Try again**, which reads the setup and the entity again.
With Whisparr not connected, the menu says _Whisparr is not connected. Connect it in Settings →
Extensions → Whisparr Sync._, with a link to the Whisparr Sync settings tab.

### An action is refused with a sentence under the control

These reasons are one attempt not finishing, so the control stays available. Fix the cause and try
again. Except where the table says otherwise, nothing was sent, nothing was changed and no
background job started. The same sentences follow **Monitor**, **Unmonitor** and a change of scope,
as well as the three items.

A scene tab states five of these under its buttons: the quality profile, root folder and folder
reasons after **Add to Whisparr**, and _Whisparr refused the change_ and _Cove could not finish the
change_ after any button. After **Exclude**, a refusal reads _Whisparr refused the request_, and no
answer from Whisparr reads _Cove could not reach Whisparr_, because the scene can be unmonitored
already.

| What you see                                                                                                                           | What it means                                                                                                                                                                                                                                                                                                                                            |
| -------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.                                                            | On an action that adds. Cove reads the quality profile before the root folder, so an instance offering neither names the quality profile.                                                                                                                                                                                                                |
| Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.                                                        | On an action that adds.                                                                                                                                                                                                                                                                                                                                  |
| Cove could not reach Whisparr. Check that Whisparr is running.                                                                         | No answer came from Whisparr. When the change itself got no answer, Whisparr may still have made it. Reload the page once Whisparr is running to see its state.                                                                                                                                                                                          |
| Whisparr refused the change. Nothing was changed. The reason is in Whisparr's System → Log Files.                                      | Whisparr refused. When Whisparr answers the read the page opens with this way, the sentence appears in the menu when you open it.                                                                                                                                                                                                                        |
| Cove could not finish the change. Nothing was changed. Try again.                                                                      | The request did not reach Whisparr, or failed inside Cove.                                                                                                                                                                                                                                                                                               |
| Your Cove account does not have access to this studio. Nothing was changed.                                                            | Your Cove account has no access to this entity.                                                                                                                                                                                                                                                                                                          |
| This is no longer in Whisparr. Reload the page.                                                                                        | On **Search all monitored** and **Add my scenes**. Whisparr no longer has the entity it had when the page opened.                                                                                                                                                                                                                                        |
| Whisparr's answer is too large for Cove to read. Reload the page.                                                                      | On any read or action. This extension's own limit, not a fault in Whisparr. A later request may be answered with less.                                                                                                                                                                                                                                   |
| Whisparr accepted the change but does not show it yet. Reload the page.                                                                | The one case where something did happen. Whisparr accepted the change, and the read straight afterwards does not show it, so what Whisparr now has is unknown. No **Link my files** job started. Reload the page, then select **Link my files**, or **Monitor all scenes** again if you chose that. In a selection run the same entity counts as failed. |
| Cove does not know this folder's path in Whisparr. Enter it under "Folder paths in Whisparr" in Settings → Extensions → Whisparr Sync. | On an action that adds. The files are in a Cove library path that is not matched to one of Whisparr's root folders. Enter the path under [Folder paths in Whisparr](./settings#folder-paths-in-whisparr), then try again.                                                                                                                                |

### The scene tab shows a message

Most messages are in a box with a heading. An amber box names a problem. A blue box is information.
Where Whisparr uses ThePornDB, the messages name ThePornDB instead of StashDB.

| Heading                                               | What to do                                                                                                                                              |
| ----------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr does not have your file                      | Select **Link my file**. See [When Whisparr does not have your file](./scenes#when-whisparr-does-not-have-your-file).                                   |
| Unable to import automatically                        | Whisparr downloaded the scene and did not import it. Finish the import in Whisparr, under **Activity** → **Queue**.                                     |
| Import failed, Download failed or Download warning    | Read the reason in Whisparr, under **Activity** → **Queue**.                                                                                            |
| Whisparr Sync setup is not finished                   | The box names the check that failed. See [A setup check fails](#a-setup-check-fails). The buttons stay unavailable until every check passes.            |
| Cove could not check the Whisparr Sync setup          | Reload the page. The buttons stay unavailable until Cove can check it.                                                                                  |
| Whisparr is not connected                             | Connect it in **Settings → Extensions → Whisparr Sync**.                                                                                                |
| Cove could not reach Whisparr                         | Check that Whisparr is running, then select **Try again**. See [A page says Cove could not reach Whisparr](#a-page-says-cove-could-not-reach-whisparr). |
| Cove could not read this again                        | The tab shows the last values it read, which can be out of date. Select **Try again**.                                                                  |
| Cove could not read the quality profile from Whisparr | Select **Try again**.                                                                                                                                   |
| Cove could not read this scene from Whisparr          | Select **Try again**.                                                                                                                                   |
| Your Cove account cannot read Whisparr status         | See [A page says your Cove account needs the Videos view permission](#a-page-says-your-cove-account-needs-the-videos-view-permission).                  |
| Your Cove account does not have access to this scene  | Ask an administrator for access to it.                                                                                                                  |
| Whisparr refused the request                          | Read the reason in Whisparr, under **System** → **Log Files**.                                                                                          |
| This video has no StashDB ID                          | Add the ID under **Remote IDs** on the video's **Edit** tab.                                                                                            |
| This video has more than one StashDB ID               | Remove the wrong IDs under **Remote IDs** on the video's **Edit** tab.                                                                                  |

These messages have no box:

| What you read                                                                                      | What it means                                                                                                      |
| -------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------ |
| Whisparr does not have this scene. Add it to monitor it or to search for it.                       | Select **Add to Whisparr**. The other buttons appear after that.                                                   |
| This scene is on Whisparr's exclusion list. Remove the exclusion to add, monitor or search for it. | Select **Remove exclusion**.                                                                                       |
| Checking the Whisparr Sync setup                                                                   | Wait. The buttons become available when every setup check passes.                                                  |
| Cove is waiting for Whisparr.                                                                      | Wait. The buttons become available when Whisparr answers.                                                          |
| Your Cove account cannot change Whisparr. It needs permission to configure extensions.             | See [A page says your Cove account cannot change Whisparr](#a-page-says-your-cove-account-cannot-change-whisparr). |

### The scene tab has no Search or no Exclude button

- **No Search.** The scene is in Whisparr's download queue and the download has not failed, or the
  scene is not in Whisparr yet, or it is excluded.
- **No Exclude.** The scene is excluded already, or it is monitored and the
  [setup check](./settings#setup-check) has not passed.

### Whisparr does not replace a file with a better one

The scene's quality profile does not allow upgrades, or the file already has the quality at which the
profile stops. When the profile allows upgrades, the scene's **Whisparr** tab shows that quality as
**Upgrades until**. Change the profile in Whisparr, under **Settings** → **Profiles**.

### Search finds nothing

Cove does not read Whisparr's indexer list and disables no control for it. With no indexer
configured, a search reaches Whisparr and finds nothing, and Cove does not explain why.
Whisparr's own screens do.

### Cove has no ID, or the wrong one, for an entity

Whisparr identifies against one metadata source, StashDB or ThePornDB, which you choose in
Whisparr. So which ID an entity needs depends on the source Whisparr uses, and an ID from the
other source does not count. Studio and performer pages show the entity's link chips, so you can
see there which IDs Cove has. You change the IDs under **Remote IDs**: in the **Edit** dialog of a
studio or performer, which you open with **Edit** on its page, or on the **Edit** tab of a video.

- **No ID.** Add the ID from the source Whisparr uses.
- **Several IDs naming different entities.** Remove the wrong ones.
- **A wrong ID.** The Missing tab says _StashDB has no scenes for this studio. Check the ID under
  "Remote IDs" in its Edit dialog._ Correct the ID, then select **Refresh**. A parent studio can say the same; see
  [A studio's Missing tab shows nothing](#a-studios-missing-tab-shows-nothing).

If you run your own metadata provider address, Cove reads it from the **Metadata provider
endpoints** option. See [Settings with no control on the page](./settings#settings-with-no-control-on-the-page).

## The Missing tab

### A studio's Missing tab shows nothing

A studio's tab lists only the scenes Whisparr files under that studio. Whisparr files each scene
under the one studio its metadata names, so a parent studio does not get the scenes of its
sub-studios. Some metadata sources list all of a network's scenes under its sub-studios. The parent
studio's tab then has no scenes and says the source has no scenes for it.

To see those scenes, open the sub-studio's page in Cove. Cove's **Include sub-studio content**
toggle does not change this tab.

The tab says the same when the studio's ID in Cove names the wrong studio at the source. If the
studio is not a parent studio, check its ID under **Remote IDs** in its **Edit** dialog and
correct it. Then select **Refresh**.

### The Missing tab shows a message instead of scenes

The tab always says which of these it is in. Only the first five clear on a **Refresh**; the rest
need something changed or a wait. With Whisparr not connected, or without the Videos view
permission, the tab shows only that message, with no search, filters or buttons. The sentences
below are as a studio page that uses StashDB shows them. The tab names the source Whisparr uses, and a performer page says "this performer".

![The Missing tab showing a message in place of scenes: Whisparr does not have this studio.](./img/missing-not-in-whisparr.jpg)

| What you see                                                                                                                               | What to do                                                                                                                                                 |
| ------------------------------------------------------------------------------------------------------------------------------------------ | ---------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Cove could not read this list. Select Refresh to try again.                                                                                | Select **Refresh** in the toolbar.                                                                                                                         |
| Cove could not reach StashDB. Select Refresh to try again.                                                                                 | Select **Refresh** in the toolbar.                                                                                                                         |
| Cove could not read the scenes Whisparr has for this studio. Select Refresh to try again.                                                  | Select **Refresh** in the toolbar.                                                                                                                         |
| Cove could not read Whisparr's exclusion list. This list can include scenes you excluded. Select Refresh to try again.                     | Select **Refresh**. The cards stay on screen.                                                                                                              |
| Cove could not read this again. These are the last values it read. Select Refresh to try again.                                            | Select **Refresh**. The cards stay on screen.                                                                                                              |
| Whisparr lists more scenes for this studio than Cove can read, so Cove cannot show which are missing.                                      | Cove reads at most 100,000 scenes or 128 MB for one studio or performer. **Refresh** gives the same result. Open the studio in Whisparr to see its scenes. |
| Whisparr is adding scenes. Whisparr has 120 of about 480 scenes for this studio so far. …                                                  | Wait. The tab reads the list again by itself.                                                                                                              |
| Whisparr has 120 of about 480 scenes for this studio. It can still be adding scenes. This list updates by itself.                          | Wait. The tab reads the list again by itself.                                                                                                              |
| Whisparr has not added the scenes StashDB has for this studio yet. Select Refresh later.                                                   | Whisparr has added no scene for two minutes. Select **Refresh** later.                                                                                     |
| This list is incomplete. Whisparr has 120 of about 480 scenes for this studio. …                                                           | Select **Add all scenes to Whisparr**. See [When the list is incomplete](./missing#when-the-list-is-incomplete).                                           |
| This list can be incomplete. Whisparr is not set to add every scene for this studio. …                                                     | Select **Add all scenes to Whisparr**. See [When the list is incomplete](./missing#when-the-list-is-incomplete).                                           |
| 40 of your 153 videos have no StashDB ID. …                                                                                                | Select **Show these videos** and add the IDs. See [Videos with no ID from the source](./missing#videos-with-no-id-from-the-source).                        |
| Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.                                                            | Connect it. See the [Settings reference](./settings).                                                                                                      |
| Your Cove account cannot read this list. It needs the Videos view permission.                                                              | See [A page says your Cove account needs the Videos view permission](#a-page-says-your-cove-account-needs-the-videos-view-permission).                     |
| Add StashDB in Settings → Data Sources & Data → Metadata Servers.                                                                          | Add the metadata server there.                                                                                                                             |
| Cove has no StashDB ID for this studio. Add it under "Remote IDs" in its Edit dialog.                                                      | Add the ID from the source Whisparr uses. An exact name match is tried as well.                                                                            |
| Cove could not tell which studio or performer this page is for. Reload the page.                                                           | Reload the page.                                                                                                                                           |
| Whisparr does not have this studio. Add it to see which of its scenes you do not have.                                                     | Select **Add to Whisparr…**. See [Browse what you do not own](./missing).                                                                                  |
| Whisparr needs a quality profile and a root folder. Add them in Whisparr's Settings → Profiles and Whisparr's Settings → Media Management. | Shown after you select a row under **Add to Whisparr…**. Add a quality profile and a root folder in Whisparr, then select the row again.                   |
| Whisparr accepted the change, but Cove could not confirm it. Reload the page.                                                              | Shown after you select a row under **Add to Whisparr…**. If Whisparr then has the studio, select **Link my files** in the Whisparr menu.                   |
| Whisparr did not add this studio. Nothing was changed. Try again.                                                                          | Shown after you select a row under **Add to Whisparr…**. Check that Whisparr is running, then select the row again.                                        |
| Whisparr monitors only new releases for this studio. The older scenes are on its exclusion list. …                                         | See [Older scenes of a studio do not appear](#older-scenes-of-a-studio-do-not-appear).                                                                     |
| Whisparr monitors only new releases for this studio. Older scenes can be absent from this list.                                            | See [Older scenes of a studio do not appear](#older-scenes-of-a-studio-do-not-appear).                                                                     |
| No titles match that search.                                                                                                               | Select **Clear search**.                                                                                                                                   |
| No scenes match these filters.                                                                                                             | Select **Clear filters**.                                                                                                                                  |
| StashDB has no scenes for this studio. Check the ID under "Remote IDs" in its Edit dialog.                                                 | Open a sub-studio, or correct the ID. See [A studio's Missing tab shows nothing](#a-studios-missing-tab-shows-nothing).                                    |
| You own every scene Whisparr has for this studio.                                                                                          | Nothing. Whisparr can have fewer scenes than StashDB.                                                                                                      |
| You own every scene Whisparr has for this studio, except the ones on its Import List Exclusions.                                           | Nothing. To list an excluded scene, remove its exclusion in Whisparr.                                                                                      |
| You own every scene StashDB has for this studio.                                                                                           | Nothing.                                                                                                                                                   |

### A filter you expected is not there

The tab leaves out a dropdown it has no values for. It does not show one greyed out. If no missing
scene names a performer, there is no **Performers** dropdown. If no missing scene carries a tag,
there is no **Tags** dropdown. If every missing scene is monitored, or none is, there is no
**Statuses** dropdown.

## Exclusions

### Older scenes of a studio do not appear

While a studio is at **Monitor new releases**, Whisparr does not add a scene released before the
date. It adds an exclusion for that scene instead, with the reason "studio after date". Those
exclusions stay when you change the scope to **Monitor all scenes**, so the older scenes stay out.
While the studio is at **Monitor new releases**, its Missing tab says that older scenes can be absent.
When the tab has no scene to list, it says _Whisparr monitors only
new releases for this studio. The older scenes are on its exclusion list._ and then gives the steps
below.

Selecting **Monitor new releases** for a studio Whisparr already has removes none of its scenes.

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

Whisparr never adds a scene on its Import List Exclusions, so its count can stop short of the
metadata source's. The line above the cards then reads, for example, _Whisparr has 1,204 of about
1,205 scenes for this studio. It does not add scenes that are on its Import List Exclusions._ A scene you excluded
is not on the list at all.

### A scene cannot be added, monitored or searched

The scene is on Whisparr's exclusion list. Cove does not add, monitor or search for an excluded scene.
Select **Remove exclusion** on the scene's **Whisparr** tab, or the **Remove exclusion** row in the
videos selection bar for several scenes.

The Missing tab refuses **Monitor** and **Search** for an excluded scene too. A scene there has no
**Whisparr** tab, so remove its exclusion in Whisparr, under **Settings** → **Import Lists** →
**Import List Exclusions**.

## Monitoring

### Unmonitor did not stop a download

**Unmonitor** stops Whisparr adding and wanting new scenes. It does not retract a scene that is
already wanted: that scene stays monitored, and Whisparr can still download it. To stop the back
catalog you marked wanted, open the entity's **Missing** tab and select **Unmonitor all listed**. See
[Mark the whole list at once](./missing#mark-the-whole-list-at-once).

### A selection is refused

One gesture takes at most 1000 studios, performers or scenes, and 100 scenes for the videos
selection's **Search** row. Select more and Cove refuses the whole gesture, says _Select 1000
or fewer at a time. Nothing was changed._ and changes nothing. Select fewer and repeat over the rest. A selection that lists every entity of a
kind reaches the limit on a library of any size.
