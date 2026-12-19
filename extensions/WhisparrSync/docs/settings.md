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
   to change. Where a check asks for the path Whisparr uses for a library folder, the
   [path field](#folder-paths-in-whisparr) is in the step too.

A done step shows a tick and one line. The first step names your Whisparr's version and address.
The second step says what the import webhook last did, as listed in
[What the status line says](#what-the-status-line-says). The current step holds its controls. A
step after the current one waits for it, even when its own checks pass. **Check again** is at the
right of the section title. Until a connection is stored, the tab shows only this section, for
example on a fresh install or after you clear the stored key.

When every check passes, or only warns, the steps go away and the section is titled **Whisparr Sync
is set up**. The line below names your Whisparr's version and address, and says when Whisparr
reports no issues. Under it, the section says what the import webhook last did. A check marked
**Warning** names a setting you may want to change, and blocks nothing. The checks that passed are
behind the line that counts them, such as **8 checks passed**. Select that line to list them.

If a check fails later, for example because Whisparr rejects the key, the steps come back with the
passing steps marked done. Where the setting is in Whisparr, **Open in Whisparr** opens its page in
a new tab.

**Until setup is done, every action that changes Whisparr is unavailable.** This includes
monitoring, **Link my files**, **Search all monitored**, **Add my scenes**, the scene tab and
Missing tab controls, the selection bar rows and **Sync library to Whisparr**. Each one names a
check that failed: the connection, then the webhook, then the first other check that failed. Outside this tab, the path Settings → Extensions → Whisparr Sync in that
message is a link to this tab. These stay available:

- Everything that only reads, such as the card badges, the Missing tab list and the scene tab's
  state.
- Every setting under [Options](#options).
- **Register in Whisparr**, once the connection check passes.
- **Count what would sync**, once the connection check passes. **Also monitor your scenes in
  Whisparr** and **Sync library to Whisparr** appear when setup is done and a count exists.
- Imports that Whisparr delivers to Cove through the import webhook.

Cove keeps a result for up to one minute. **Check again** checks everything now. When that check
cannot run, the section says _Cove could not run the checks again. This is the last result._ above
the last result. Cove also checks again after you save changes, save or remove a folder path,
select **Register in Whisparr** or select **Test connection**.

### The checks

The checks run in this order. A check that needs an earlier check to pass does not run until that
check passes. When the connection check fails, no other check runs. When Cove cannot reach
Whisparr, the first step also says when Whisparr last answered a connection test.

| Check                                            | Passes when                                                                                                    |
| ------------------------------------------------ | -------------------------------------------------------------------------------------------------------------- |
| Whisparr connection                              | An address and an API key are stored, Whisparr answers at that address, accepts the key and is Whisparr v5.    |
| Metadata source                                  | Whisparr reports StashDB or ThePornDB as its scene metadata source.                                            |
| Cove metadata server (warns only)                | Cove has a metadata server, with an API key, for the source Whisparr uses.                                     |
| Root folder, one row per Whisparr root folder    | The root folder is one of Cove's library folders, or a folder inside one, at the path Whisparr reaches it at.  |
| File renaming                                    | Whisparr's **Rename Movies** and **Rename Scenes** are both off.                                               |
| Hard links                                       | Whisparr's **Use Hardlinks instead of Copy** is on.                                                            |
| Library write access, one row per library folder | Cove can make its `.wsync` folder in the library folder, write a file in it, and give that file a second name. |
| Import webhook                                   | Whisparr holds Cove's import webhook.                                                                          |
| Monitor New Items (warns only)                   | Whisparr's **Monitor New Items** is on.                                                                        |

[A setup check fails](./troubleshooting#a-setup-check-fails) says how to fix each check. The two
warning checks warn instead of failing.

The library write access check runs only on library folders that match a Whisparr root folder. It leaves
the `.wsync` folder and its `.coveignore` file in place. See
[What appears in your library folders](./linking#what-appears-in-your-library-folders).

### Whisparr health

Under the steps, or under the warnings once setup is done, **Whisparr health** lists the messages
your Whisparr's own health checks report, such as an indexer that keeps failing or a download client
Whisparr cannot reach. They are the same messages Whisparr shows under **System** > **Status**.

- An error reads in red, a warning in amber, and a notice in grey.
- A message that Whisparr links to a page carries a **Wiki** link that opens that page in a new tab.
- When Whisparr reports nothing, the block is not shown. When no setup check fails
  either, the setup check says **Whisparr reports no issues.**
- When Cove cannot read the messages, it says so. It never shows that as no issues.
- While the first step is current, the block is not shown. The step already says why Cove cannot
  reach Whisparr.

Cove reads the messages when the tab opens. When you open the tab again within 30 seconds, it shows the messages it already read. They do not block any action. Fix them in Whisparr.

## Whisparr on your dashboard

The **Whisparr** widget puts three facts on Cove's home dashboard. To add it:

1. On Cove's home page, select **Customize**.
2. Select **Add Widget**.
3. Select **Whisparr**.
4. Select **Done**.

The widget shows:

- Whether Whisparr Sync is set up. When a setup check fails, it names the check to fix first.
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
- If Cove has no metadata server yet, the file is on hold. Under the file, the page shows _On hold
  until you add a metadata server in Settings → Data Sources & Data → Metadata Servers._ Add the
  server, then select **Try again** on the file.
- Cove uses the scene ID that Whisparr sent with the file. If you add an ID to the scene in
  Whisparr later, **Try again** does not see it.

Some files have no **Try again**:

- A file that was listed before you updated Whisparr Sync.
- A file whose path is longer than 512 characters, or whose scene ID is longer than 128
  characters.

Import such a file yourself, then select **Dismiss all**.

## Library sync

Adds the scenes you have to Whisparr and links your files to them. Whisparr then does not list them
as missing. Nothing in this card is stored as a setting. The card is not shown while the Whisparr
connection check fails. Until setup is done, it offers only the count and says _You can sync when
setup is done._

| Control                              | What it does                                                                                                                                                                                                                                                                                                                  |
| ------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Count what would sync                | Counts your scenes as **Not yet in Whisparr**, **Already in Whisparr** and **Skipped, no StashDB ID** (or ThePornDB). Under **Already in Whisparr**, it says how many have no file recorded. Once a count exists it reads **Count again**. Unavailable while a sync runs, and while Cove checks the setup or cannot check it. |
| Also monitor your scenes in Whisparr | Shown once setup is done and a count found identified scenes. Off each time the page loads. When on, the sync also monitors each scene it adds or finds. Whisparr may then download a better copy of a monitored scene, if its quality profile allows upgrades.                                                               |
| Sync library to Whisparr             | Shown once every [setup check](#setup-check) passes and a count exists. Unavailable while a count runs. Asks you to confirm, then runs in the background. Follow it in **Settings → Operations → Jobs**. Nothing is downloaded.                                                                                               |

The card shows how old the count is. A count that could not finish says so, until you count again
or start a sync. Starting a sync clears the count. While the sync runs, the card says _A library
sync is already running. Follow it in Settings → Operations → Jobs._ Cove counts again when the sync ends. If
that count cannot finish, the card says so. If the sync itself stops before it finishes, the card
says _The sync did not finish. The reason is in Settings → Operations → Jobs._ A count is kept for a day, or
until Cove restarts.

Beside the buttons, the page says why **Sync library to Whisparr** is unavailable. **Last synced**
says when a sync last finished. A sync that could not reach Whisparr does not change it. It is cleared when you save a different Whisparr address.

A video is skipped when it has no StashDB ID in Cove, because Whisparr finds scenes only by that
ID. When the count skips any video, select **Show these videos** under the skipped figure to open
them in the **Tagger** view of Cove's Videos page. Match them to StashDB there, then count again.
The list also shows a video whose StashDB ID is stored under a different spelling of the StashDB
address, which the count did not skip.

[Link the files you already own](./linking#starting-the-run-that-finishes-the-job) says when to
run it again.

## Options

The last card on the tab. Each setting is in a row that you select to open. A closed row shows what
is stored. A row is left out while its controls are in the [setup check](#setup-check), and the
folder row is left out while the connection check fails. A folder path and a registration take
effect at once. **Save changes** stores every other setting. Closing a row keeps what you typed.

### Connection

The Whisparr instance Cove keeps in step with. The closed row shows the stored address. While the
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
Whisparr** links use it, and use the Whisparr address while it is blank. The field is behind **My
browser opens Whisparr at another address**.

Beside the API key, _Key is set_ says a key is stored. The page never shows the key itself.

#### Controls

| Control          | What it does                                                                                                                                                                                                                                                                                                                |
| ---------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Test connection  | Asks the instance who it is and reports the answer. When you have changed nothing, it tests the **stored** connection and records the version the setup check names. When you have edited the address or typed a key, it tests that pair and records no version, because the instance it reaches may not be the stored one. |
| Save changes     | In the bar at the foot of the page, present only while something is unsaved. Stores every unsaved setting on this tab, and the key only if you typed one or cleared it. **Discard** beside it returns every field to what is stored.                                                                                        |
| Clear stored key | Marks the stored key for removal. It is removed when you save, not when you press this. The page says _Key will be removed when you save_.                                                                                                                                                                                  |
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
under **Use another URL, or add the webhook by hand**. That section opens by itself when the URL
points at `localhost` or `127.0.0.1`, or when Whisparr refuses a registration.

| Setting     | What it does                      | Default                                             | Valid values                                                                                                                                        |
| ----------- | --------------------------------- | --------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| Webhook URL | The URL Whisparr is told to call. | Built from the address your browser reached Cove on | An absolute `http` or `https` URL. Only its scheme, host, port and path prefix are used; the route after that and the secret are always Cove's own. |

Correct the URL when Whisparr reaches Cove somewhere other than you do - a different host name
inside a container network, or Cove behind a reverse proxy on a subpath. Leave the path as it is.
Your correction is stored when you register, so it survives a page refresh.

When the URL points at `localhost` or `127.0.0.1`, the page warns you under the field: a Whisparr in a container
cannot reach Cove there. You can still register it, because a Whisparr on the same machine outside a
container does reach it.

The URL carries no secret. The webhook secret goes in a request header instead, because proxies and
load balancers record URLs in their logs. **Register in Whisparr** sets that header for you.

| Control              | What it does                                                                                                                                                                                                                                  |
| -------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Copy URL             | Copies the URL as shown, for pasting into Whisparr yourself.                                                                                                                                                                                  |
| Register in Whisparr | In the second setup step. Writes the webhook into the connected instance, then reads its notification list back and reports what it found there. Unavailable until the connection check passes, and while the **Webhook URL** field is empty. |
| Register again       | In the **Import webhook** row under **Options**, once the webhook is registered. Does the same as **Register in Whisparr**.                                                                                                                   |
| Copy header value    | Copies the webhook secret, for the header of a webhook you add in Whisparr yourself.                                                                                                                                                          |

Registering twice leaves one entry: the second registration moves the existing one rather than adding
a second.

To add the webhook in Whisparr yourself, create a Webhook connection. Paste the copied URL into
**Webhook URL**. Under **Headers**, add the header name the page shows, with the copied header value.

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

When Whisparr refuses a registration, the page says _Whisparr did not add the webhook. Check the
webhook URL._ followed by what Whisparr answered. See
[Whisparr refuses the registration](./troubleshooting#whisparr-refuses-the-registration).

A delivery that lands in one of the folders Cove keeps for Whisparr is given a place in your own
library first, and it is that place Cove records. Where Cove can find no place for it, the delivery
is refused. See [A file Cove did not put there](./troubleshooting#a-file-cove-did-not-put-there).

A standing note appears while deliveries carry the secret in the URL. It has no dismiss control.
See
[The page says the webhook secret travels in the URL](./troubleshooting#the-page-says-the-webhook-secret-travels-in-the-url).

### Imports and scans

What Cove does with a file that Whisparr imports, or that a Cove scan finds. The closed row shows
both choices, such as _Keep both files. New files are not linked after a scan._

#### When Whisparr replaces a file

What happens to the scene Cove already holds when Whisparr delivers a better file for it.

- **Keep both files**, the default: the scene lists both files until Cove's next scan finds the old
  one gone. Cove removes nothing from disk.
- **Keep only the new file**: the new file replaces the old one in the scene. The old file stays on
  disk for Whisparr to remove.

**Save changes** stores the choice.

#### Link new files after each Cove scan

Off by default. When on, each Cove library scan starts a background job that links the files the
scan added to the scenes Whisparr already holds. A file whose scene you identify after the scan is
linked when you identify it. Turn the setting on or off, then select **Save changes** in the bar at
the foot of the page. Only files Cove adds after that save are linked. See
[Link new files after each Cove scan](./linking#link-new-files-after-each-cove-scan).

### Folder paths in Whisparr

This row appears only when there is a folder to list. Whisparr reaches your files at its own
paths, and the row lists each Cove library folder whose Whisparr path Cove could not work out,
plus each one you set yourself. The closed row counts them, such as _2 folders listed._ It opens by
itself when a folder needs a path, or when Cove cannot read the folders. Each line pairs the library
folder with the path Whisparr reaches it at. Where there is no path, the line says _no path yet_, or
_found by Cove_ when Cove worked the path out itself. While a **Root folder** check asks for a path,
the lines that need one are in the third setup step at the top of the tab instead.

Each line starts with one of three labels. **Path found** means the path works and there is nothing
to do. **Needs a path** means Cove could not work the path out and a path you type would settle it.
**Needs a scanned video** means Cove has scanned no video in the folder yet, so it has nothing to
check a path with, and no path you type would change that. Put one video in the folder, scan the
library, then select **Check again**.

| Control          | What it does                                                                                                                                                                           |
| ---------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Path in Whisparr | The path your Whisparr reaches this library folder at. When a path is in force, the field holds it and reads _Leave blank to let Cove find the path again._ Saving it blank does that. |
| Save             | Checks the path with Whisparr and stores it. It is stored at once, not by **Save changes**.                                                                                            |
| Change           | Opens the path field on a line marked **Path found**. While the field is open, the button reads **Cancel** and closes it.                                                              |
| Remove this path | Removes the path in force, on a line where no new path can be typed.                                                                                                                   |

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

**Callback host** you never type directly: it is written for you from the webhook URL you edit,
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
