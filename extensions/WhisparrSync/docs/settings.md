---
id: settings
title: Settings reference
sidebar_position: 7
---

Every Whisparr Sync setting, grouped by the section it appears in on the **Whisparr Sync** settings
tab (Settings → Extensions → Whisparr Sync), in the order the page shows them. Defaults are what a
fresh install uses.

## Setup check

A checklist at the top of the tab. Cove checks your Whisparr and your library folders, and marks each
check **Passed**, **Failed**, **Warning** or **Not checked**. A failed check says what is wrong and
what to change. A warning names a setting you may want to change, and blocks nothing.

**While a check fails, every action that changes Whisparr is unavailable.** This includes
monitoring, **Reflect owned**, **Search all monitored**, **Add all missing**, the scene tab and
Missing tab controls, the selection bar rows and **Sync library to Whisparr**. Each one states the
first check that failed. Outside this tab, the path Settings → Extensions → Whisparr Sync in that
message is a link to this tab. These stay available:

- Everything that only reads, such as the card badges, the Missing tab list and the scene tab's
  state.
- Every control on this tab except **Sync library to Whisparr**. **Register in Whisparr** needs only
  the connection check to pass.
- Imports that Whisparr delivers to Cove through the callback.

Cove keeps a result for up to one minute. **Check again** checks everything now. Cove also checks
again after you save changes, save or withdraw a folder path, select **Register in Whisparr** or
select **Test connection**.

### The checks

The checks run in this order. A check that needs an earlier check to pass shows as not run until
that check passes. When the connection check fails, no other check runs.

| Check                                            | Passes when                                                                                                    | How to fix a failure                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| ------------------------------------------------ | -------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr connection                              | An address and an API key are stored, Whisparr answers at that address, accepts the key and is Whisparr v5.    | Under [Connection](#connection), enter the address and the key, then select **Save changes**. [What a failed test says](#what-a-failed-test-says) explains each answer.                                                                                                                                                                                                                                                                                                                                                                                                 |
| Metadata source                                  | Whisparr reports StashDB or ThePornDB as its scene metadata source.                                            | Whisparr asks for the source during its first-time setup. Finish that setup in Whisparr, then select **Check again**.                                                                                                                                                                                                                                                                                                                                                                                                                                                   |
| Cove metadata server (warns only)                | Cove has a metadata server, with an API key, for the source Whisparr uses.                                     | In Cove, go to **Settings → Data Sources & Data → Metadata Servers** and add the server with its API key, then select **Check again**. Without it, scenes Whisparr imports reach Cove without their details, and the Missing tab cannot list scenes.                                                                                                                                                                                                                                                                                                                    |
| Root folder, one row per Whisparr root folder    | The root folder is one of Cove's library folders, or a folder inside one, at the path Whisparr reaches it at.  | When Whisparr has no root folder, add one in Whisparr under **Settings → Media Management**, in **Root Folders**. When a root folder matches no Cove library folder, add the folder that holds it as a library path in Cove, or remove the root folder from Whisparr. If Cove cannot work out the path Whisparr uses, enter it under [Where Whisparr holds your folders](#where-whisparr-holds-your-folders). A library folder Cove has scanned no video in yet gives Cove nothing to compare with: put one video in it, scan the library, then select **Check again**. |
| File renaming                                    | Whisparr's **Rename Movies** and **Rename Scenes** are both off.                                               | In Whisparr, go to **Settings → Media Management**. In **Movie Naming**, turn both off, then save. With renaming on, Whisparr moves the files Cove gives it out of the folders Cove made for them.                                                                                                                                                                                                                                                                                                                                                                      |
| Hard links                                       | Whisparr's **Use Hardlinks instead of Copy** is on.                                                            | In Whisparr, go to **Settings → Media Management**. In **Importing**, turn **Use Hardlinks instead of Copy** on, then save. With it off, Whisparr copies every file in full and your library uses twice the disk.                                                                                                                                                                                                                                                                                                                                                       |
| Library write access, one row per library folder | Cove can make its `.wsync` folder in the library folder, write a file in it, and give that file a second name. | See [When the library write access check fails](#when-the-library-write-access-check-fails).                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |
| Import webhook                                   | Whisparr holds Cove's import webhook.                                                                          | Under [Import webhook](#import-webhook), select **Register in Whisparr**.                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| Monitor New Items (warns only)                   | Whisparr's **Monitor New Items** is on.                                                                        | In Whisparr, go to **Settings → General** and turn **Monitor New Items** on, then save. With it off, Whisparr adds the new scenes it finds for a studio or performer you monitor, but does not monitor them, so it does not download them.                                                                                                                                                                                                                                                                                                                              |

When Cove cannot read a Whisparr setting, the check fails and says so. Cove does not assume a
value. Make sure Whisparr is running, then select **Check again**. The two warning checks warn
instead of failing.

The library write access check runs only on library folders that match a Whisparr root folder. It leaves
the `.wsync` folder and its `.coveignore` file in place. See
[What appears in your library folders](./linking.md#what-appears-in-your-library-folders).

### When the library write access check fails

The row names the library folder. Cove either could not write in it, or could not give a file a
second name there.

- **Cove cannot write in the folder.** Give the user that Cove runs as write access to the library
  folder. If Cove runs in Docker, check two things in Cove's container settings. The library mount
  must not end in `:ro`, which makes it read-only. The user the container runs as must own the
  folder, or belong to a group that can write it. Many images set that user with `PUID` and `PGID`.
- **The storage refuses a second name.** Hard links work only on storage that supports them. Drives
  formatted as FAT32 or exFAT do not, and some network shares do not. Move the library folder to
  storage that supports hard links.

### A run that finds setup incomplete

A run that you start, or that starts when you turn monitoring on, checks the setup again when it
begins. If a check fails then, the run sends nothing to Whisparr, and its line in Cove's job list
says which check failed, for example: _Nothing was sent to Whisparr. Whisparr Sync is not set up.
This check failed: Hard links. Settings → Extensions → Whisparr Sync shows each check and what to
change._

A selection run checks again before it links files. It has already applied the monitoring by then,
so it links nothing and keeps the monitoring it applied.

## Whisparr health

Beneath the setup check, **Whisparr health** lists the messages your Whisparr's own health checks
report, such as an indexer that keeps failing or a download client Whisparr cannot reach. They are
the same messages Whisparr shows under **System** > **Status**.

- An error reads in red, a warning in amber, and a notice in grey.
- A message that Whisparr links to a page carries a **Wiki** link that opens that page in a new tab.
- When Whisparr reports nothing, the section reads **No issues with your configuration**.
- When Cove cannot read the messages, it says so. It never shows that as no issues.
- With no instance connected, the section is not shown.

Cove reads the messages when the tab opens. When you open the tab again within 30 seconds, it shows the messages it already read. They do not block any action. Fix them in Whisparr.

## Whisparr on your dashboard

The **Whisparr** widget puts three facts on Cove's home dashboard. To add it:

1. On Cove's home page, select **Customize**.
2. Select **Add Widget**.
3. Select **Whisparr**.
4. Select **Done**.

The widget shows:

- Whether Whisparr Sync is set up. When a setup check fails, it names the first check that failed.
- How many items Whisparr's download queue holds, in Whisparr's own words, such as **3 queue
  items.** or **Queue is empty.** It counts every item in Whisparr's queue, as Whisparr's queue badge
  does by default.
- When the last import reached Cove through the import webhook, or **No import has reached Cove
  yet.**

**Open Whisparr Sync settings** opens this tab, where each problem is stated and fixed. When Cove
cannot read the queue and a setup check fails, the widget leaves out the queue. When Cove cannot
read the queue and every check passes, it says so and reads the queue again. It never shows an
unread queue as an empty queue. The widget changes nothing in Whisparr. A person who cannot
view videos in Cove is not offered it.

## Files that did not reach your library

A red block under the setup check lists the files Whisparr imported that Cove did not take in,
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
| Cove couldn't place this file in your library, so it stayed where Whisparr put it.             | See [A file Cove did not put there](./linking.md#a-file-cove-did-not-put-there).                                                                                                        |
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
**Dismiss**.

A line shows only its newest three files. When those leave the block, the line still counts the
older files it no longer lists.

A separate line counts the files Cove's regular catch-up could not take in and has moved past. No
later import clears that count.

**Dismiss** clears every line and the count. It takes nothing in and tries nothing again. Select it
once you have fixed the cause, or have taken the files in yourself.

### Try a file again

Fix the reason first. Then select **Try again** under the file. Cove runs its import for that one
file again, with what Whisparr reported when the file arrived.

- If Cove takes the file in, the file leaves the block. Like any import, this clears the whole line
  of its root folder.
- If Cove still cannot take the file in, the file stays listed under the reason Cove found this
  time. Under the file, the page shows _Cove tried again and still could not take this file in._
  The sentence shows until you leave or reload the page, or select **Try again** on another file.
  The file stays listed after that.
- Cove uses the scene ID that Whisparr sent with the file. If you add an ID to the scene in
  Whisparr later, **Try again** does not see it.

Some files have no **Try again**:

- A file that was listed before you updated Whisparr Sync.
- A file whose path is longer than 512 characters, or whose scene ID is longer than 128
  characters.

Take such a file in yourself, then select **Dismiss**.

## Where Whisparr holds your folders

This section appears only when there is a folder to list. Whisparr reaches your files at its own
paths, and the section lists each Cove library folder whose Whisparr path Cove could not work out,
plus each one you set yourself. Each row pairs the library folder with the path Whisparr reaches it
at, or _no path yet_.

Each row starts with one of three labels. **Settled** means the path works and there is nothing to
do. **Needs a path** means Cove could not work the path out and a path you type would settle it.
**Needs a scanned video** means Cove has scanned no video in the folder yet, so it has nothing to
check a path with, and no path you type would change that. Put one video in the folder, scan the
library, then select **Check again** under **Setup checks**.

| Control            | What it does                                                                                                                                                  |
| ------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Path field         | The path your Whisparr reaches this library folder at. The empty field reads _Leave it blank to let Cove work the path out again._ Saving it blank does that. |
| Save               | Checks the path with Whisparr and stores it. It is stored at once, not by **Save changes**.                                                                   |
| Change             | Opens the path field on a row that is already settled.                                                                                                        |
| Withdraw this path | Removes the path in force, on a row where no new path can be typed.                                                                                           |

Until a folder has a path, adding a studio, performer or scene whose files are in it is refused
with _Cove doesn't know where Whisparr keeps this folder. Enter its path under "Where Whisparr holds
your folders" in Settings → Extensions → Whisparr Sync._ The path in that message is a link to
this tab. See
[Link the files you already own](./linking.md) for what Cove builds inside those folders.

## Connection

The Whisparr instance Cove keeps in step with. Whisparr Sync works with Whisparr v5 only. Whisparr
v5 has no release channel yet, so use a develop build.

### Fields

| Setting              | What it does                                                                                      | Default                                | Valid values                                                                                                                                                                                            |
| -------------------- | ------------------------------------------------------------------------------------------------- | -------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr address     | The address Cove itself reaches Whisparr on.                                                      | Empty                                  | An absolute `http` or `https` URL, including the port, for example `http://whisparr:6969`. No scheme is added for you: an address without one counts as no address, and the page asks you to enter one. |
| API key              | The key Cove authenticates to that instance with. Read it from Whisparr's own Settings → General. | None stored                            | Whisparr's API key, as that instance shows it. Leave the field blank to keep the key already stored.                                                                                                    |
| Whisparr web address | Where your browser opens Whisparr. The **Open in Whisparr** links use it.                         | Empty, which uses the Whisparr address | An absolute `http` or `https` URL, including the port, for example `http://localhost:6969`. A value without a scheme counts as empty.                                                                   |

The address is the one **Cove** reaches Whisparr on, which is not always the one your browser uses.
If Cove runs in a container, that is usually the container name and port rather than `localhost`.
Fill in **Whisparr web address** when your browser reaches Whisparr somewhere else. The **Open in
Whisparr** links use it, and use the Whisparr address while it is blank.

### What the section tells you

Two lines above the fields, which measure different things and are never merged:

- **Whisparr reported \<version\> · verified \<when\>** - the version string that instance sent, and
  when a test against the stored address last read it. It reads _Whisparr version not verified yet_
  until a test succeeds.
- **Whisparr last reachable \<when\>** - when the instance last answered a **Test connection** at
  the stored address, even an answer that turned the key down. It reads _Whisparr has not answered
  yet_ until one does.

Only **Test connection** moves either line. Monitoring, searching and every other request to
Whisparr leave them as they were, so an old time does not mean Whisparr stopped answering. A test
that reaches Whisparr and fails moves the reachable line and leaves the version line as it was.

Beside the API key, one of four states: _Key is set_, _Key not stored_, _New key will be saved_, or
_Key will be removed when you save_.

### Controls

| Control          | What it does                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| ---------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Test connection  | Asks the instance who it is and reports the answer. When a key is already stored and you have changed nothing, it tests the **stored** connection, and that is the only test that updates the version line. When you have edited the address or typed a key, it tests that pair and records no version, because the instance it reaches may not be the stored one. Any test of the stored address that gets an answer updates the reachable line. |
| Save changes     | In the bar at the foot of the page, present only while something is unsaved. Stores every unsaved setting on this tab, and the key only if you typed one or cleared it. **Discard** beside it returns every field to what is stored.                                                                                                                                                                                                              |
| Clear stored key | Marks the stored key for removal. It is removed when you save, not when you press this.                                                                                                                                                                                                                                                                                                                                                           |
| Keep stored key  | Undoes **Clear stored key** before you save.                                                                                                                                                                                                                                                                                                                                                                                                      |

Editing the address clears a test result, because the result described the address that was in the
field when it ran. Trailing slashes and letter case do not count as an edit. With the address edited
and the key field blank, **Test connection** is unavailable and says _Enter the Whisparr API key to
test this address._

### What a failed test says

Five answers, kept apart on purpose, because each sends you somewhere different:

| The page says                                                                                                                           | What it means                                                                                                            |
| --------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------ |
| Enter the Whisparr address and API key above…                                                                                           | Nothing was entered, so nothing was tried.                                                                               |
| Nothing answered at \<address\>…                                                                                                        | The request left Cove and got no answer. Check the address and port, and that Whisparr is running.                       |
| Whisparr turned that API key down…                                                                                                      | Something answered and refused the key. Check the key, not the address.                                                  |
| \<address\> answered, but not as a Whisparr API…                                                                                        | Something is at that address, but it is not Whisparr's API.                                                              |
| That instance is \<app\> \<version\>, not Whisparr… / That instance is Whisparr \<version\>. Whisparr Sync works only with Whisparr v5… | Whisparr's API answered on a version this extension does not manage, or another \*arr application answered in its place. |

## Import webhook

The address Whisparr calls when it finishes an import.

| Setting          | What it does                          | Default                                             | Valid values                                                                                                                                        |
| ---------------- | ------------------------------------- | --------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| Callback address | The address Whisparr is told to call. | Built from the address your browser reached Cove on | An absolute `http` or `https` URL. Only its scheme, host, port and path prefix are used; the route after that and the secret are always Cove's own. |

Correct the address when Whisparr reaches Cove somewhere other than you do - a different host name
inside a container network, or Cove behind a reverse proxy on a subpath. Your correction is stored
when you register, so it survives a page refresh.

When the address points at `localhost` or `127.0.0.1`, the page warns you: a Whisparr in a container
cannot reach Cove there. You can still register it, because a Whisparr on the same machine outside a
container does reach it.

The address carries no secret. The callback secret goes in a request header instead, because
proxies and load balancers record addresses in their logs. **Register in Whisparr** sets that header
for you.

### Controls

| Control              | What it does                                                                                                                                                           |
| -------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Copy URL             | Copies the address as shown, for pasting into Whisparr yourself.                                                                                                       |
| Register in Whisparr | Writes the callback into the connected instance, then reads its notification list back and reports what it found there. Unavailable until the connection check passes. |
| Copy header value    | Copies the callback secret, for the header of a webhook you add in Whisparr yourself.                                                                                  |

Registering twice leaves one entry: the second registration moves the existing one rather than adding
a second.

To add the webhook in Whisparr yourself, create a Webhook connection. Paste the copied address into
**Webhook URL**. Under **Headers**, add the header name the page shows, with the copied header value.

Cove also finds a Webhook connection you added in Whisparr yourself, whatever you named it, when its
**Webhook URL** goes to Cove's callback address. It counts as registered, and **Register in Whisparr**
updates that connection rather than adding a second.

### What the status line says

| The page says                                              | What it means                                                                                                     |
| ---------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------- |
| Cove has not checked this instance for its callback yet.   | Nothing has asked this instance. Not the same as absent.                                                          |
| Cove's callback is not registered at this address.         | Cove looked, and Whisparr holds no callback at the address shown.                                                 |
| Registered, but no import has reached Cove through it yet. | The registration is there. No import has arrived through it, which is what a wrong callback address looks like.   |
| Registered. Last import: 10 min ago.                       | The last import arrived that long ago. Whisparr's **Test** of the connection is not an import and does not count. |

The status line shows what Cove last found in Whisparr. Cove looks again when you select
**Register in Whisparr**, when you test the saved connection, and each time the setup checks run.

When Whisparr refuses a registration, the status line adds what Whisparr answered, such as
_Connection refused (localhost:5073)_, and names the address an earlier registration still points
at. Whisparr tests the address before it saves it, so it refuses
an address it cannot reach itself. A Whisparr that runs in Docker reaches Cove at
`host.docker.internal`, not at `localhost`.

A delivery that lands in one of the folders Cove keeps for Whisparr is given a place in your own
library first, and it is that place Cove records. Where Cove can find no place for it, the delivery
is refused and the page says _Cove couldn't place this file in your library, so it stayed where
Whisparr put it._ The file itself is left untouched where Whisparr put it. See
[Link the files you already own](./linking.md) for what those folders are.

A standing note appears while deliveries carry the secret in the address, where proxies and load
balancers record it. Registering again from the page moves it out of the address, and the note clears
itself once a delivery arrives that way. There is no dismiss control: it goes when the fact goes.

## When Whisparr replaces a file

What happens to the scene Cove already holds when Whisparr delivers a better file for it.

| Setting           | What it does                                                     | Default         | Valid values                                    |
| ----------------- | ---------------------------------------------------------------- | --------------- | ----------------------------------------------- |
| Replacement files | Decides whether the scene keeps its old file beside the new one. | Keep both files | **Keep both files**, **Keep only the new file** |

- **Keep both files**: both files stay, until Cove's next scan notices the old one is gone. Nothing
  is removed from disk.
- **Keep only the new file**: the new file replaces the old one in the scene. The old file stays on
  disk for Whisparr to remove.

**Save changes** stores the choice.

## Sync your library to Whisparr

Adds the scenes you already have to Whisparr and links your files to them, so Whisparr knows you
have them and does not treat them as missing. Only **Link new files after each Cove scan** is stored
as a setting.

| Control                              | What it does                                                                                                                                                                                                                                                               |
| ------------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Count what would sync                | Counts your scenes as **Not yet in Whisparr**, **Already in Whisparr**, **Of those, with no file recorded** and **Skipped, no StashDB ID** (or ThePornDB). Once a count exists it reads **Refresh**. Unavailable while the Whisparr connection check fails or a sync runs. |
| Also monitor your scenes in Whisparr | Off each time the page loads. When on, the run also monitors each scene it adds or finds. Whisparr may then download a better copy of a monitored scene, if its quality profile allows upgrades.                                                                           |
| Sync library to Whisparr             | Unavailable until every [setup check](#setup-check) passes and a count exists, and while a count runs. Asks you to confirm, then runs in the background. Follow it with the **Jobs** button in Cove's top bar. Nothing is downloaded.                                      |

The card shows how old the count is. A count that could not finish says so, until you count again
or start a sync. Starting a sync clears the count, and Cove counts again when the sync ends. If that
count cannot finish, the card says so. A count is kept for a day, or until Cove restarts.

Under the sync button, **Last synced** says when a sync last finished. A sync that could not reach
Whisparr does not change it. It is cleared when you save a different Whisparr address.

A video is skipped when it has no StashDB Remote ID in Cove, because Whisparr finds scenes only by
that ID. Select the skipped figure to open those videos in the **Tagger** view of Cove's Videos page.
Match them to StashDB there, then count again. The list also shows a video whose StashDB ID is
stored under a different spelling of the StashDB address, which the count did not skip.

[Link the files you already own](./linking.md#starting-the-run-that-finishes-the-job) says when to
run it again.

### Link new files after each Cove scan

Off by default. When on, each Cove library scan starts a background job that links the files the
scan added to the scenes Whisparr already holds. A file whose scene you identify after the scan is
linked when you identify it. Turn the setting on or off, then select **Save changes** in the bar at
the foot of the page. Only files Cove adds after that save are linked. See
[Link new files after each Cove scan](./linking.md#link-new-files-after-each-cove-scan).

## Options with no control in the page

Three options exist in Whisparr Sync's stored settings and have **no control on the settings tab**.
They are listed here because they are part of what the extension stores, not because you can set them
from the page.

| Option                      | What it is for                                                                     | Default                                  | Read today                  |
| --------------------------- | ---------------------------------------------------------------------------------- | ---------------------------------------- | --------------------------- |
| Callback host               | The host the callback address is built on before a registration exists.            | Blank - derived from the request host    | Yes                         |
| Metadata provider endpoints | The address of StashDB and of ThePornDB in Cove, where it is not the standard one. | Blank - each provider's standard address | Yes, by the import path     |
| Default monitor scope       | The scope used when a caller does not ask for one. Both scopes are non-grabbing.   | Future Scenes                            | Yes, by both monitor routes |

**Callback host** you never type directly: it is written for you from the callback address you edit,
which is what makes that edit survive a refresh.

**Metadata provider endpoints** tells Cove where to find the metadata source your Whisparr uses.
Leave it blank unless Cove reaches that source at a non-standard address.

**Default monitor scope** is the scope a monitor request is carried out at when it names none. Both
the single-entity route and the bulk one read this same stored value, so a selection cannot behave
differently from a click. The entity menu and the selection bar both name a scope for a studio, so
in the shipped interface this decides a studio's scope only for a request that came from somewhere
else.

Saving the settings tab never touches any of the three: the page submits no value for them, and a
save leaves whatever is stored exactly as it was.
