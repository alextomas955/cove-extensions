---
id: settings
title: Settings reference
sidebar_position: 7
---

Every Whisparr Sync setting, grouped by the section it appears in on the **Whisparr Sync** settings
tab (Settings → Extensions → Whisparr Sync), in the order the page shows them. Defaults are what a
fresh install uses.

## Setup check

The section at the top of the tab. Until Whisparr Sync is set up, it is titled **Set up Whisparr
Sync** and shows three numbered steps:

1. **Connect to Whisparr**: enter the [address and the API key](#fields), then select **Connect**.
   Cove tests the pair and stores it only when Whisparr accepts it. Connecting downloads nothing.
   If the connection check fails later, this step holds the address, the API key and **Test
   connection** again. Correct them, then select **Save changes**.
2. **Register the import webhook**: select **Register in Whisparr**. The step holds the
   [webhook URL](#import-webhook).
3. **Check folders and Whisparr settings**: the step lists each check that fails or warns, with what
   to change, and **Check again** under the list. Where a check asks for the path Whisparr uses for
   a library path, the [path field](#folder-paths-in-whisparr) is in the step too.

A finished step shows a tick and one line. The first step names the Whisparr version and address.
The second step says what the import webhook last did, as listed in
[What the status line says](#what-the-status-line-says). The current step holds its controls. A
step after the current one waits for it, even when its own checks pass. A current step that failed
shows a red mark in place of its number, and its first line says what failed. Until a connection
is stored, the tab shows only this section, for example on a fresh install or after you clear the
stored key.

When every check passes, or only warns, the steps go away and the section is titled **Whisparr Sync
is set up**, with **Check again** at the right of the title. The line below names the Whisparr
version and address. Under it, the section says what the import webhook last did, then when the
checks last ran, such as _Last checked: 12 min ago._ The section does not run them again on its own,
so a Whisparr that stopped since then still reads as set up until you select **Check again**.
**Sync library to Whisparr** checks the setup again before it sends anything. A check marked
**Warning** names a setting you may want to change, and blocks nothing. The checks that passed are
behind the line that counts them, such as **8 checks passed**. Select that line to list them.

If a check fails later, for example because Whisparr refuses the key, the steps come back with the
passing steps marked done. A failed check is marked **Failed**. Where the fix is a setting in
Whisparr, the place in the sentence, such as **Whisparr's Settings → Media Management**, is a link
that opens that page in a new tab.

If Cove cannot check the setup at all, the section says _Cove could not check the Whisparr Sync
setup. Select Check again._ and shows **Check again** at the right of the title.

If your Cove account lacks the Videos view permission, the section says _Your Cove account cannot
read the Whisparr Sync setup. It needs the Videos view permission._ It shows no **Check again**,
because each read needs that permission. Every action that changes Whisparr gives the same reason.
Ask an administrator to add the permission to your role.

**Until setup is finished, every action that changes Whisparr is unavailable.** This includes
monitoring, **Link my files**, **Search all monitored**, **Add my scenes**, the scene tab and
Missing tab controls, the selection bar rows and **Sync library to Whisparr**. Each one names a
check that failed: the connection, then the webhook, then the first other check that failed.
Outside this tab, the path Settings → Extensions → Whisparr Sync in that message is a link to this
tab when your Cove account can open Cove's settings. These stay available:

- Everything that only reads, such as the card badges, the Missing tab list and the scene tab's
  state.
- Every setting under [Options](#options).
- **Register in Whisparr**, once the connection check passes.
- **Count what would sync**, once the connection check passes. **Sync library to Whisparr** stays
  on the page, unavailable, with the reason, such as _Unavailable until the Import webhook check
  passes._ **Also monitor your scenes in Whisparr** appears when setup is finished and a count
  found identified scenes.
- Imports that Whisparr delivers to Cove through the import webhook.

Cove keeps a result for up to one minute. **Check again** checks everything now. When that check
cannot run, the section says _Cove could not run the checks again. This is the last result._ above
the last result. Cove also checks again after you save changes, save or remove a folder path,
select **Register in Whisparr** or select **Test connection**.

### The checks

The checks run in this order. A check that needs an earlier check to pass does not run until that
check passes. When the connection check fails, no other check runs. When Cove cannot reach
Whisparr, the first step also says when Whisparr last answered a connection test.

| Check                                          | Passes when                                                                                                  |
| ---------------------------------------------- | ------------------------------------------------------------------------------------------------------------ |
| Whisparr connection                            | An address and an API key are stored, Whisparr answers at that address, accepts the key and is Whisparr v5.  |
| Metadata source                                | Whisparr reports StashDB or ThePornDB as its scene metadata source.                                          |
| Cove metadata server (warns only)              | Cove has a metadata server, with an API key, for the source Whisparr uses.                                   |
| Root folder, one row per Whisparr root folder  | The root folder is one of Cove's library paths, or a folder inside one, at the path Whisparr reaches it at.  |
| File renaming                                  | Whisparr's **Rename Movies** and **Rename Scenes** are both off.                                             |
| Hard links                                     | Whisparr's **Use Hardlinks instead of Copy** is on.                                                          |
| Library write access, one row per library path | Cove can make its `.wsync` folder in the library path, write a file in it, and give that file a second name. |
| Import webhook                                 | Whisparr has Cove's import webhook.                                                                          |
| Monitor New Items (warns only)                 | Whisparr's **Monitor New Items** is on.                                                                      |

[A setup check fails](./troubleshooting#a-setup-check-fails) says how to fix each check. The two
warning checks warn instead of failing.

The library write access check runs only on library paths that match a Whisparr root folder. It
leaves the `.wsync` folder and its `.coveignore` file in place. See
[What appears in your library paths](./linking#what-appears-in-your-library-paths).

### Whisparr health

Under the steps, or under the warnings once setup is finished, **Whisparr health** lists the
messages Whisparr's own health checks report, such as an indexer that keeps failing or a download client
Whisparr cannot reach. They are the same messages Whisparr shows under **System** > **Status**.

- An error reads in red with a stop mark, a warning in amber with a triangle, and a notice in grey.
- A message that Whisparr links to a page carries a **Wiki** link that opens that page in a new tab.
- When Whisparr reports nothing, the block is not shown.
- When Cove cannot read the messages, it says _Cove could not read Whisparr's health messages._
  with **Try again** beside it. It never shows that as no issues.
- While the first step is current, the block is not shown. The step already says why Cove cannot
  reach Whisparr.

Cove reads the messages when the tab opens. When you open the tab again within 30 seconds, it shows the messages it already read. They do not block any action. Fix them in Whisparr.

## Whisparr on your dashboard

The **Whisparr Sync** widget puts three facts on Cove's home dashboard. To add it:

1. On Cove's home page, select **Customize**.
2. Select **Add Widget**.
3. Select **Whisparr Sync**.
4. Select **Done**.

The widget shows three rows:

| Row             | What it shows                                                                                                                                        |
| --------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Setup**       | **Ready**, or **Not finished** with the check to fix first, such as _The Import webhook check failed._                                               |
| **Queue**       | How many items are in Whisparr's download queue, such as **3 items**, or **Empty**. It counts every item, as Whisparr's queue badge does by default. |
| **Last import** | When the last import reached Cove through the import webhook, or **None yet**.                                                                       |

**Open settings** opens this tab, where each problem is stated and fixed. The widget offers it only
to an account that Cove shows this tab to. See
[Who can open and change these settings](#who-can-open-and-change-these-settings). While setup is
not finished, the widget shows only the **Setup** row. When Cove cannot read the queue, the row says
**Could not read**, and Cove reads the queue again. It never shows an unread queue as an empty
queue. The widget changes nothing in Whisparr. A person who cannot
view videos in Cove is not offered it.

## Files that did not reach your library

A block marked in red under the setup check lists the files Whisparr imported that Cove did not import,
headed _Some files Whisparr imported are not in your Cove library_. It appears only when there is
something to list. Each file states the reason. **Try again** runs the import for one file
again. **Dismiss all** asks you to confirm, then clears the block.
[Files that did not reach your library](./troubleshooting#files-that-did-not-reach-your-library)
says what to do for each reason.

### Try a file again

Fix the reason first. Then select **Try again** beside the file. Cove runs its import for that one
file again, with what Whisparr reported when the file arrived.

- If Cove imports the file, the file leaves the block. Like any import, this clears the whole line
  of its root folder.
- If Cove still cannot import the file, the file stays listed under the reason Cove found this
  time. Under the file, the page shows _Cove tried again and could not import this file._
  The sentence shows until you leave or reload the page, or select **Try again** on another file.
  The file stays listed after that.
- If Cove has no metadata server yet, the file is on hold. Under the file, the page shows _Cove holds
  this file until you add a metadata server in Settings → Data Sources & Data → Metadata Servers._
  Add the server, then select **Try again** on the file.
- Cove uses the scene ID that Whisparr sent with the file. If you add an ID to the scene in
  Whisparr later, **Try again** does not see it.

Some files have no **Try again**:

- A file that was listed before you updated Whisparr Sync.
- A file whose path is longer than 512 characters, or whose scene ID is longer than 128
  characters.

Import such a file yourself, then select **Dismiss all**.

## Library sync

Adds the scenes you have to Whisparr and links your files to them. Whisparr then does not show them
as missing. Nothing in this card is stored as a setting. The card is not shown while the Whisparr
connection check fails. Until setup is finished, **Sync library to Whisparr** is unavailable and
names the check that failed, such as _Unavailable until the Import webhook check passes._

| Control                              | What it does                                                                                                                                                                                                                                                                                                                  |
| ------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Count what would sync                | Counts your scenes as **Not yet in Whisparr**, **Already in Whisparr** and **Skipped, no StashDB ID** (or ThePornDB). Under **Already in Whisparr**, it says how many have no file recorded. Once a count exists it reads **Count again**. Unavailable while a sync runs, and while Cove checks the setup or cannot check it. |
| Also monitor your scenes in Whisparr | Shown once setup is finished and a count found identified scenes. Off each time the page loads. When on, the sync also monitors each scene it adds or finds. Whisparr may then download a better copy of a monitored scene, if its quality profile allows upgrades.                                                           |
| Sync library to Whisparr             | Available once every [setup check](#setup-check) passes and a count exists. Unavailable while a count runs. Asks you to confirm, then runs in the background. Its progress is in **Settings → Operations → Jobs**. Nothing is downloaded.                                                                                     |

The card shows how old the count is, such as _Last count: 5 min ago._ When a count you started
finishes, the card states what it found under the controls, such as _Count finished: 5,898 not yet in
Whisparr, 0 already in Whisparr, 1,648 skipped with no StashDB ID._ A count that could not finish
says so, until you count again or start a sync. While the sync runs, the last figures stay on screen
and the card says _The library sync is running. Its progress is in Settings → Operations → Jobs._
Cove counts again when the sync ends. If that count cannot finish, the figures stay and the card
says _These figures are from before the last sync._ When the sync ends, the card states its result,
such as _120 scenes added, 30 already in Whisparr, 4 failed._ Cove records only these counts, not
why each scene failed. If the sync itself stops before it finishes, the card says _The sync did not
finish. The reason is in Settings → Operations → Jobs._
This is what you see when Whisparr stops answering during the sync. See
[A job ends with Whisparr stopped answering](./troubleshooting#a-job-ends-with-whisparr-stopped-answering).
A count is kept for a day, or until Cove restarts.

Beside the buttons, the page says why **Sync library to Whisparr** is unavailable. **Last sync**
says when a sync last finished. A sync that could not reach Whisparr does not change it. It is
cleared when you save a different Whisparr address.

A video is skipped when it has no StashDB ID in Cove, because Whisparr finds scenes only by that
ID. When the count skips any video, the skipped figure says so and offers **Show these videos**.
Select it to open them in the **Tagger** view of Cove's Videos page. Add StashDB IDs to them there,
then select **Count again**.
The list also shows a video whose StashDB ID is stored under a different spelling of the StashDB
address, which the count did not skip.

[Link the files you already own](./linking#starting-the-run-that-finishes-the-job) says when to
run it again.

## Options

The last card on the tab. Each setting is in a row that you select to open. A closed row shows what
is stored. A row is left out while its controls are in the current [setup check](#setup-check)
step, and the folder row is left out while the connection check fails. A folder path and a registration take
effect at once. **Save changes** stores every other setting. Closing a row keeps what you typed.

### Connection

The Whisparr instance Cove connects to. The closed row shows the stored address. While the
connection check fails, these controls are in the first setup step instead. They stay there while
Cove checks a saved connection again. Whisparr Sync works
with Whisparr v5 only. Whisparr v5 has no release channel yet, so use a develop build.

#### Fields

| Setting              | What it does                                                                                      | Default                                | Valid values                                                                                                                                                                                            |
| -------------------- | ------------------------------------------------------------------------------------------------- | -------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr address     | The address Cove itself reaches Whisparr on.                                                      | Empty                                  | An absolute `http` or `https` URL, including the port, for example `http://whisparr:6969`. No scheme is added for you: an address without one counts as no address, and the page asks you to enter one. |
| API key              | The key Cove authenticates to that instance with. Read it from Whisparr's own Settings → General. | None stored                            | Whisparr's API key, as that instance shows it. Leave the field blank to keep the key already stored.                                                                                                    |
| Whisparr web address | Where your browser opens Whisparr. The **Open in Whisparr** links use it.                         | Empty, which uses the Whisparr address | An absolute `http` or `https` URL, including the port, for example `http://localhost:6969`. A value without a scheme counts as empty.                                                                   |

The address is the one **Cove** reaches Whisparr on, which is not always the one your browser uses.
If Cove runs in a container, that is usually the container name and port rather than `localhost`.
Fill in **Whisparr web address** when your browser reaches Whisparr somewhere else. The **Open in
Whisparr** links and the links to Whisparr's settings pages use it, and use the Whisparr address
while it is blank. The field is behind **Use a different address for Open in Whisparr links**. An
address without `http://` or `https://` shows _Enter the full Whisparr web address, with http:// or
https://._ under the field.

Inside the API key field, **Key stored** says a key is stored. It says nothing about whether the key
is valid. The page never shows the key itself. After Whisparr refuses a key, the pill is hidden and
the field says _Enter the API key from Whisparr's Settings → General._

#### Controls

| Control          | What it does                                                                                                                                                                                                                                                                                                                |
| ---------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Test connection  | Asks the instance who it is and reports the answer. When you have changed nothing, it tests the **stored** connection and records the version the setup check names. When you have edited the address or typed a key, it tests that pair and records no version, because the instance it reaches may not be the stored one. |
| Save changes     | In the bar at the foot of the page, present only while something is unsaved. Stores every unsaved setting on this tab, and the key only if you typed one or cleared it. **Discard** beside it returns every field to what is stored.                                                                                        |
| Clear stored key | A link under the API key field. Marks the stored key for removal. It is removed when you save, not when you select this. The page says _The key is removed when you save._                                                                                                                                                  |
| Keep stored key  | Undoes **Clear stored key** before you save.                                                                                                                                                                                                                                                                                |

Editing the address clears a test result, because the result described the address that was in the
field when it ran. Trailing slashes and letter case do not count as an edit. With the address edited
and the key field blank, **Test connection** is unavailable and says _Enter the Whisparr API key to
test this address._

A failed test gives one of five answers. [Test connection fails](./troubleshooting#test-connection-fails)
says what each one means.

### Import webhook

The URL Whisparr calls when it finishes an import. The closed row shows the URL Whisparr has
registered.
While the webhook is missing, these controls are in the second setup step at the top of the tab,
under **Change the URL, or add the webhook yourself**. That section opens by itself when the URL
points at `localhost` or `127.0.0.1`, or when Whisparr refuses a registration.

| Setting     | What it does                      | Default                                             | Valid values                                                                                                                                        |
| ----------- | --------------------------------- | --------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| Webhook URL | The URL Whisparr is told to call. | Built from the address your browser reached Cove on | An absolute `http` or `https` URL. Only its scheme, host, port and path prefix are used; the route after that and the secret are always Cove's own. |

Behind a reverse proxy, the URL is built from the scheme and host the proxy forwards in its
`X-Forwarded-Proto` and `X-Forwarded-Host` headers, when it sends them.

Correct the URL when Whisparr reaches Cove somewhere other than you do - a different host name
inside a container network, or a reverse proxy in front of Cove. Leave the path as it is.
Your correction is stored when Whisparr accepts the registration, so it survives a page refresh. A URL
Whisparr refuses is not stored: it stays in the field for you to correct, and the closed row goes on
showing the URL Whisparr still holds.

When the URL points at `localhost` or `127.0.0.1`, the page warns you under the field: a Whisparr in a container
cannot reach Cove there. You can still register it, because a Whisparr on the same machine outside a
container does reach it.

The URL carries no secret. The webhook secret goes in a request header instead, because proxies and
load balancers record URLs in their logs. **Register in Whisparr** sets that header for you.

| Control              | What it does                                                                                                                                                                                                                                  |
| -------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Copy URL             | Beside the URL field. Copies the URL as shown, for pasting into Whisparr yourself.                                                                                                                                                            |
| Register in Whisparr | In the second setup step. Writes the webhook into the connected instance, then reads its notification list back and reports what it found there. Unavailable until the connection check passes, and while the **Webhook URL** field is empty. |
| Register again       | In the **Import webhook** row under **Options**, once the webhook is registered. Does the same as **Register in Whisparr**.                                                                                                                   |
| Copy header value    | Copies the webhook secret, for the header of a webhook you add in Whisparr yourself. The page shows the header name and hides the value.                                                                                                      |

Registering twice leaves one entry: the second registration moves the existing one rather than adding
a second.

To add the webhook yourself, add a Webhook connection in Whisparr's **Settings → Connect**. Paste
the copied URL into **Webhook URL**. Under **Headers**, add the header name the page shows, with the
copied header value.

Cove also finds a Webhook connection you added in Whisparr yourself, whatever you named it, when its
**Webhook URL** goes to Cove's webhook URL. It counts as registered, and **Register in Whisparr**
updates that connection rather than adding a second.

#### What the status line says

| The page says                                       | What it means                                                                                                     |
| --------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------- |
| Cove has not checked the import webhook yet.        | Nothing has asked this instance. Not the same as absent.                                                          |
| Whisparr does not have Cove's import webhook.       | Cove looked, and Whisparr has no webhook to Cove. Register it in the second setup step at the top of the tab.     |
| Import webhook registered. No import yet.           | The registration is there. No import has arrived through it, which is what a wrong webhook URL looks like.        |
| Import webhook registered. Last import: 10 min ago. | The last import arrived that long ago. Whisparr's **Test** of the connection is not an import and does not count. |

The status line is in the [setup check](#setup-check). It shows what Cove last found in Whisparr. Cove looks again when you select
**Register in Whisparr**, when you test the saved connection, and each time the setup checks run.

When Whisparr refuses a registration, the page says _Whisparr refused the webhook. Check the
webhook URL._ followed by what Whisparr answered. The sentence stays until you edit the URL or
register again. See
[Whisparr refuses the registration](./troubleshooting#whisparr-refuses-the-registration).

A delivery that lands in one of the folders Cove keeps for Whisparr is given a place in your own
library first, and it is that place Cove records. Where Cove can find no place for it, the delivery
is refused. See [A file Cove did not put there](./troubleshooting#a-file-cove-did-not-put-there).

A standing note appears while deliveries carry the secret in the URL. It has no dismiss control.
See
[The page says the webhook secret is in the URL](./troubleshooting#the-page-says-the-webhook-secret-is-in-the-url).

### Imports and scans

What Cove does with a file that Whisparr imports, or that a Cove scan finds. The closed row shows
both choices, such as _Keep both files. New files are not linked after a scan._

#### When Whisparr replaces a file

What happens to the scene Cove already holds when Whisparr delivers a new file for it. This applies
to every new file Whisparr delivers for the scene, not only to a better file. For example, it also
applies when Whisparr imports the scene again after you deleted its file in Whisparr.

- **Keep both files**, the default: the scene holds both files. Cove plays the file it played
  before. To play the new file, open the scene's **File Info** tab and select **Set as primary** on
  the new file.
- **Keep only the new file**: the scene holds only the new file, and Cove plays it. Cove shows the
  old file on no scene.

With either choice, the old file stays in your library folder. Whisparr deletes only its own name
for the old file in the `.wsync` folder. Cove deletes no file. To get the space back, see
[The old file stays after an upgrade](./troubleshooting#the-old-file-stays-after-an-upgrade).

Whisparr can give the new file the same name as the old file, for example when its file name
format has no quality in it. Then Cove adds a code in brackets to the end of the new file's name,
such as `Scene (38-100).mp4`. The old file keeps its name.

**Save changes** stores the choice.

#### Link new files after each Cove scan

Off by default. When on, each Cove library scan starts a background job that links the files the
scan added to the scenes Whisparr already has. A file whose scene you identify after the scan is
linked when you identify it. Turn the setting on or off, then select **Save changes** in the bar at
the foot of the page. Only files Cove adds after that save are linked. See
[Link new files after each Cove scan](./linking#link-new-files-after-each-cove-scan).

### Folder paths in Whisparr

This row appears only when there is a folder to list. Whisparr reaches your files at its own
paths, and the row lists each Cove library path whose Whisparr path Cove could not work out, plus
each one you set yourself. The closed row counts them, such as _2 folders._ It opens by
itself when a folder needs a path, or when Cove cannot read the folders. Each line shows the
library path. Where you set a path, an arrow follows it with the path Whisparr reaches it at. While
a **Root folder** check asks for a path, the lines that need one are in the third setup step at the
top of the tab instead.

Each line starts with one of three labels. **Path found** means the path works and there is nothing
to do. **Needs a path** means Cove could not work the path out and a path you type would settle it.
**Needs a scanned video** means Cove has scanned no video in the folder yet, so it has nothing to
check a path with, and no path you type would change that. Add one video to the folder and scan the
library. Then select **Check again**.

| Control          | What it does                                                                                                                                                                    |
| ---------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Path in Whisparr | The path Whisparr reaches this library path at. When a path is in force, the field holds it and reads _Leave blank to let Cove find the path again._ Saving it blank does that. |
| Save             | Checks the path with Whisparr and stores it. It is stored at once, not by **Save changes**.                                                                                     |
| Change           | Opens the path field on a line marked **Path found**. While the field is open, the button reads **Cancel** and closes it.                                                       |
| Remove this path | Removes the path in force, on a line where no new path can be typed.                                                                                                            |

After a save, the line says _Path saved._ or _Path removed. Cove finds the path itself again._ When
Whisparr has no file of the right size at the path, the line names the paths Cove asked about, for
example _Whisparr has no file of the right size under /data/videos. Check the path and save again._

Until a folder has a path, adding a studio, performer or scene whose files are in it is refused
with _Cove does not know this folder's path in Whisparr. Enter it under "Folder paths in Whisparr"
in Settings → Extensions → Whisparr Sync._ The path in that message is a link to this tab. See
[Link the files you already own](./linking) for what Cove builds inside those folders.

## Settings with no control on the page

Three options exist in Whisparr Sync's stored settings and have **no control on the settings tab**.
They are listed here because they are part of what the extension stores, not because you can set them
from the page.

| Option                      | What it is for                                                                     | Default                                  | Read today                  |
| --------------------------- | ---------------------------------------------------------------------------------- | ---------------------------------------- | --------------------------- |
| Callback host               | The host the webhook URL is built on before a registration exists.                 | Blank - derived from the request host    | Yes                         |
| Metadata provider endpoints | The address of StashDB and of ThePornDB in Cove, where it is not the standard one. | Blank - each provider's standard address | Yes, by the import path     |
| Default monitor scope       | The scope used when a caller does not ask for one. Both scopes are non-grabbing.   | Future Scenes                            | Yes, by both monitor routes |

**Callback host** you never type directly: it is written for you from the webhook URL when Whisparr
accepts a registration, which is what makes that URL survive a refresh.

**Metadata provider endpoints** tells Cove where to find the metadata source Whisparr uses.
Leave it blank unless Cove reaches that source at a non-standard address.

**Default monitor scope** is the scope a monitor request is carried out at when it names none. Both
the single-entity route and the bulk one read this same stored value, so a selection cannot behave
differently from a single entity. The entity menu and the selection bar both name a scope for a studio, so
in the shipped interface this decides a studio's scope only for a request that came from somewhere
else.

Saving the settings tab never touches any of the three: the page submits no value for them, and a
save leaves whatever is stored exactly as it was.

## Who can open and change these settings

The account that created Cove can do everything here. Any other account needs these Cove
permissions in its role:

| To do this                                                                                                                                                   | The role needs                                                       |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------ | -------------------------------------------------------------------- |
| See Whisparr Sync anywhere in Cove.                                                                                                                          | Permission to view extensions (`extensions.read`).                   |
| See this tab under **Settings → Extensions**.                                                                                                                | Permission to change application settings (`system.settings.write`). |
| Read what Whisparr has, on this tab, the dashboard widget, and studio, performer and video pages.                                                            | The **Videos** view permission (`videos.read`).                      |
| Save this tab, connect, register the webhook, check again, sync the library, and use any control that changes Whisparr on studio, performer and video pages. | Permission to configure extensions (`extensions.configure`).         |

Without `system.settings.write`, Cove does not show this tab. Opening its address shows your own
account page instead, so `extensions.configure` alone does not reach these settings. No default
Viewer or Member role holds either permission.

## Uninstall Whisparr Sync

Cove keeps an extension's data when you uninstall it. After you uninstall Whisparr Sync:

- Cove's database still holds its settings, the Whisparr address, the Whisparr API key and the
  webhook secret. If you install Whisparr Sync again, they come back.
- Whisparr still has the **Cove Whisparr Sync** webhook connection. Its calls to Cove fail.

To also remove the API key and the webhook connection:

1. On this tab, under **Options**, open **Connection** and select **Clear stored key**.
2. Select **Save changes**.
3. In Whisparr, go to **Settings → Connect** and select **Cove Whisparr Sync**.
4. Select **Delete**, then select **Delete** in the confirmation.
5. In Cove, go to **Settings → Extensions → Installed Extensions**.
6. Beside **Whisparr Sync**, select **Uninstall**, then select **Uninstall** in the confirmation.

The webhook secret has no control on this tab, so it stays in Cove's database.
