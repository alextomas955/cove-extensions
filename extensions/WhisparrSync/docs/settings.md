---
id: settings
title: Settings reference
sidebar_position: 7
---

Every Whisparr Sync setting, grouped by the card it appears in on the **Whisparr Sync** settings tab
(Settings → Extensions → Whisparr Sync). Defaults are what a fresh install uses.

The tab shows these cards, from top to bottom:

- **Set up Whisparr Sync** while a [setup check](#setup-check) fails, or **[Status](#status)** once
  every check passes.
- **[Settings](#settings)**: what Whisparr Sync does.
- **[Connection](#connection)**: where Cove and Whisparr reach each other.
- **[Library sync](#library-sync)**: adds the scenes you have to Whisparr.

Until a connection is stored, for example on a fresh install, the tab shows only the setup steps.
While the connection check fails, it shows the setup steps and **Settings**. A notice about
[Whisparr's own file renaming](#whisparrs-own-file-renaming) and the list of [files that did not
reach your library](#files-that-did-not-reach-your-library) come first when there is something to
say.

## Setup check

Until Whisparr Sync is set up, the card is titled **Set up Whisparr Sync** and shows three numbered
steps:

1. **Connect to Whisparr**: enter the [address and the API key](#fields), then select **Connect**.
   Cove tests the pair and stores it only when Whisparr accepts it. Then Cove does the second step
   too. Connecting downloads nothing. While the Renamer extension is on, connecting also turns
   [Whisparr's own file renaming](#whisparrs-own-file-renaming) off.
   If the connection check fails later, this step holds the address, the API key and **Test
   connection** again. Correct them, then select **Save changes**.
2. **Let Whisparr tell Cove about downloads**: Cove finds an address Whisparr can reach it at and
   gives Whisparr the webhook there. If this step is still current, select **Connect Whisparr to
   Cove**. See [Import webhook](#import-webhook).
3. **Check folders and Whisparr settings**: the step lists each check that fails or warns, with what
   to change, and **Check again** under the list. Where a check asks for the path Whisparr uses for
   a library path, the [path field](#library-paths) is in the step too.

A finished step shows a tick and one line. The first step names the Whisparr version and address.
The second step says _Whisparr reaches Cove at_ and the address. The current step holds its
controls. A step after the current one waits for it, even when its own checks pass. A current step
that failed shows its number in red, and its first line says what failed.

If a check fails later, the steps come back in place of the **Status** card, with the passing steps
marked done. When the connection is what fails, for example because Whisparr is not running, the
card is titled **Whisparr Sync has stopped**. A failed check is marked **Failed**. What a new setup
has not added yet, such as Whisparr's first root folder or a first video in the library, is not
marked **Failed**. Its step lists what to add.
Where the fix is a setting in Whisparr, the place in the sentence, such as **Whisparr's Settings →
Media Management**, is a link that opens that page in a new tab.

If Cove cannot check the setup at all, the card says _Cove could not check the Whisparr Sync
setup. Select Check again._ and shows **Check again** at the right of the title.

If your Cove account lacks the Videos view permission, the card says _Your Cove account cannot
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
- Every setting under [Settings](#settings).
- **Connect Whisparr to Cove** and **Try this address**, once the connection check passes.
- **Turn it off** and **Turn it on**, the buttons on two of [the checks](#the-checks).
- **Count what would sync**, once the connection check passes. After a count, **Sync library to
  Whisparr** is unavailable and gives the reason, such as _Unavailable until the Import webhook
  check passes._ **Also monitor your scenes in Whisparr** appears when setup is finished and a count
  found identified scenes.
- Imports that Whisparr delivers to Cove through the import webhook.

Cove keeps a result for up to one minute. **Check again** checks everything now. When that check
cannot run, the card says _Cove could not run the checks again. This is the last result._ above the
last result. Cove also checks again after you save changes, save or remove a path under **Library
paths**, select **Connect Whisparr to Cove**, select **Try this address** or select **Test
connection**.

### Status

When every check passes, or only warns, the steps go away and the **Status** card takes their place.
It is titled _Connected to Whisparr_ and the version, with **Check again** beside it. It shows:

- **Last import**: when the last import reached Cove through the import webhook. See
  [What the status line says](#what-the-status-line-says).
- **Next: add the scenes you have to Whisparr.** while no library sync has run. The link moves to
  the [Library sync](#library-sync) card.
- Each check marked **Warning**. It names a setting you may want to change, and blocks nothing.
- What Whisparr itself reports, such as **Whisparr reports 2 messages**. See
  [Messages from Whisparr](#messages-from-whisparr).
- The checks that passed and when they ran, such as **8 checks passed 12 min ago**. Select the line
  to list them.

The card does not run the checks again on its own, so a Whisparr that stopped since then still reads
as connected until you select **Check again**. **Sync library to Whisparr** checks the setup again
before it sends anything.

### Messages from Whisparr

Whisparr runs health checks of its own, and reports for example an indexer that keeps failing or a
download client it cannot reach. The **Status** card counts these messages, such as **Whisparr
reports 1 message**. Select the line to read them. They are the same messages Whisparr shows under
**System → Status**. **Open Whisparr's System → Status** under the list opens that page in a new
tab.

Setup does not need these messages, and they block no action. Fix one in Whisparr when it stops
Whisparr from finding or downloading scenes. One that names **Cove Whisparr Sync** is about the
import webhook. See [Whisparr cannot reach Cove](./troubleshooting#whisparr-cannot-reach-cove).

- An error has a red stop mark, a warning an amber triangle, and a notice a grey mark.
- A message that Whisparr links to a page carries a **Wiki** link that opens that page in a new tab.
- When Whisparr reports nothing, the line is not shown.
- When Cove cannot read the messages, the card says _Cove could not read the messages from
  Whisparr._ with **Try again** beside it. It never shows that as no messages.
- The messages are not shown while the setup steps are.

Cove reads the messages when the tab opens. When you open the tab again within 30 seconds, it shows
the messages it already read.

### The checks

The checks run in this order. A check that needs an earlier check to pass does not run until that
check passes. When the connection check fails, no other check runs. When Cove cannot reach
Whisparr, the first step also says when Whisparr last answered a connection test.

| Check                                          | Passes when                                                                                                                                                               |
| ---------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr connection                            | An address and an API key are stored, Whisparr answers at that address, accepts the key and is Whisparr v5.                                                               |
| Metadata source                                | Whisparr reports StashDB or ThePornDB as its scene metadata source.                                                                                                       |
| Cove metadata server (warns only)              | Cove has a metadata server, with an API key, for the source Whisparr uses.                                                                                                |
| Root folder, one row per Whisparr root folder  | The root folder is one of Cove's library paths, or a folder inside one, at the path Whisparr reaches it at.                                                               |
| File renaming                                  | Whisparr's **Automatically Rename Folders and Files** is off. While the Renamer extension is on, this check also warns when **Rename Movies** or **Rename Scenes** is on. |
| Hard links                                     | Whisparr's **Use Hardlinks instead of Copy** is on.                                                                                                                       |
| Library write access, one row per library path | Cove can make its `.wsync` folder in the library path, write a file in it, and give that file a second name.                                                              |
| Import webhook                                 | Whisparr has Cove's import webhook.                                                                                                                                       |
| Monitor New Items (warns only)                 | Whisparr's **Monitor New Items** is on.                                                                                                                                   |

[A setup check fails](./troubleshooting#a-setup-check-fails) says how to fix each check. A check
that warns blocks nothing.

Two checks have a button that changes the setting in Whisparr for you. When the **File renaming**
check fails, **Turn it off** turns **Automatically Rename Folders and Files** off. When the **Hard
links** check fails, **Turn it on** turns **Use Hardlinks instead of Copy** on. Neither changes any
other Whisparr setting. An account without permission to configure extensions sees what to change in
Whisparr instead of the button.

The library write access check runs only on library paths that match a Whisparr root folder. It
leaves the `.wsync` folder and its `.coveignore` file in place. See
[What appears in your library paths](./linking#what-appears-in-your-library-paths).

### Whisparr's own file renaming

Whisparr can rename files, and so can the Renamer extension. While Renamer is on, Cove turns three
settings off in Whisparr's **Settings → Media Management**: **Rename Movies**, **Rename Scenes** and
**Automatically Rename Folders and Files**. A notice at the top of this tab, _Renamer names your
files_, then says which of them it turned off. **Dismiss** takes the notice away. If Whisparr does not
accept a change, the **File renaming** check fails or warns.

Without Renamer, or while it is off, **Rename Movies** and **Rename Scenes** are yours and Cove does
not change them. Once you turn Renamer off, the notice reads _Renamer is off_ and holds two buttons:

- **Turn on Whisparr's renaming** turns **Rename Movies** and **Rename Scenes** on again, if Cove
  turned them off. It is unavailable while Cove cannot reach Whisparr.
- **Leave it off** changes nothing in Whisparr, and Cove does not ask again.

If you already chose in another browser window, the notice says _This was already decided in another
window, so nothing was changed._

The notice can take up to a minute to follow a change to Renamer. When you save a different Whisparr
address, Cove forgets what it turned off, so turn the two settings on in Whisparr yourself if you
want them. See [Who names a new download](./linking#who-names-a-new-download).

**Automatically Rename Folders and Files** must stay off with or without Renamer, so Cove never offers
to turn it back on.

## Whisparr on your dashboard

The **Whisparr Sync** widget shows Whisparr's queue and the last import on Cove's home dashboard. To
add it:

1. On Cove's home page, select **Customize**.
2. Select **Add Widget**.
3. Select **Whisparr Sync**.
4. Select **Done**.

The widget shows two values:

| Value           | What it shows                                                                                                                                        |
| --------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Queue**       | How many items are in Whisparr's download queue, such as **3 items**, or **Empty**. It counts every item, as Whisparr's queue badge does by default. |
| **Last import** | When the last import reached Cove through the import webhook, or **None yet**.                                                                       |

While Renamer is on, a line under the values says that Cove turned Whisparr's file renaming off,
until you select **Dismiss** on this tab.

A notice takes the place of the values while Whisparr Sync cannot work:

| The widget says                     | What to do                                                                                                               |
| ----------------------------------- | ------------------------------------------------------------------------------------------------------------------------ |
| Whisparr is not connected           | Select **Open settings** and connect Whisparr.                                                                           |
| Whisparr Sync setup is not finished | The notice names the check to fix first, such as _The Import webhook check failed._ Select **Open settings** and fix it. |
| Cove could not reach Whisparr       | Check that Whisparr is running, then select **Try again**. Cove also asks again by itself for some minutes.              |

A value reads **Could not read** when Cove could not read it. The widget shows **Setup** only when
Cove could not read the setup. It never shows an unread queue as an empty queue.

**Open settings** opens this tab. The widget offers it only to an account that Cove shows this tab
to. See [Who can open and change these settings](#who-can-open-and-change-these-settings). The widget
changes nothing in Whisparr. A person who cannot view videos in Cove is not offered it.

## Files that did not reach your library

The card _Cove did not import these files from Whisparr_ appears at the top of the tab only when there
is something to list. It lists the files under the reason Cove found, with the next step for each
reason. **Try again** runs the import for one file again. **Dismiss all** asks you to confirm, then
clears the card. No file is deleted.
[Files that did not reach your library](./troubleshooting#files-that-did-not-reach-your-library)
says what to do for each reason.

### Try a file again

Fix the reason first. Then select **Try again** beside the file. Cove runs its import for that one
file again, with what Whisparr reported when the file arrived.

- If Cove imports the file, only that file leaves the card, and the page names the file and says that
  it _is in your Cove library._
- If the file is no longer on the list, for example because it was dismissed in another window, the
  page says _Cove did not try \<file\> again. It is no longer listed here._ Nothing was imported.
- If Cove still cannot import the file, the file stays listed under the reason Cove found this time.
  Under the file, the page shows _Cove tried again and could not import this file._ The sentence
  shows until you leave or reload the page, or select **Try again** on another file. The file stays
  listed after that.
- If Cove has no metadata server yet, the file is on hold. Under the file, the page shows _Cove needs a
  metadata server to import this file. Add one in Settings → Data Sources & Data → Metadata Servers._
  Add the server, then select **Try again** on the file.
- Cove uses the scene ID that Whisparr sent with the file. If you add an ID to the scene in
  Whisparr later, **Try again** does not see it.

Some files have no **Try again**. Under each, the page shows _Cove cannot try this file again._

- A file of a scene Cove could not find, where Whisparr did not send an ID for the scene.
- A file that was listed before you updated Whisparr Sync.
- A file whose path is longer than 512 characters, or whose scene ID is longer than 128
  characters.

Import such a file yourself, then select **Dismiss all**.

## Settings

These settings are always on the page. A change is stored when you select **Save changes** in the
bar at the foot of the page. **Discard** beside it returns every field to what is stored.

![The Settings card: quality profile, what happens when Whisparr replaces a file, linking after a scan, and which performers show in Whisparr.](./img/settings.jpg)

### Quality profile

The Whisparr quality profile that Cove gives to each studio, performer and scene it adds. The
profile decides which files Whisparr accepts, and when it replaces a file with a better one. You
edit the profiles in Whisparr, under **Settings → Profiles**.

| Setting         | What it does                                                          | Default                                                              | Valid values                    |
| --------------- | --------------------------------------------------------------------- | -------------------------------------------------------------------- | ------------------------------- |
| Quality profile | Sets the profile of every studio, performer and scene that Cove adds. | The first profile in Whisparr, which the list marks with _(default)_ | Any quality profile in Whisparr |

A change applies to what Cove adds from then on. What is already in Whisparr keeps its profile. To
change that, edit it in Whisparr.

- If you delete the chosen profile in Whisparr, the list shows its name with _no longer in
  Whisparr_, and Cove adds nothing until you choose another profile.
- If Whisparr has no quality profile, the list shows _None_. Add a profile in Whisparr first.
- While you change the Whisparr address, the list is unavailable. Save the new address first, then
  choose a profile of that Whisparr.

There is no setting for the root folder. Cove uses the Whisparr root folder that holds your files.
See [Which root folder an add uses](#which-root-folder-an-add-uses).

### When Whisparr replaces a file

What happens to the scene Cove already holds when Whisparr delivers a new file for it. This applies
to every new file Whisparr delivers for the scene, not only to a better file. For example, it also
applies when Whisparr imports the scene again after you deleted its file in Whisparr.

- **Keep both files**, the default: the scene holds both files. Cove plays the file it played
  before. To play the new file, open the scene's **File Info** tab and select **Set as primary** on
  the new file. Then select **Set as primary** in the dialog.
- **Keep only the new file**: the scene holds only the new file, and Cove plays it. Cove shows the
  old file on no scene.

Whisparr deletes the file it replaces, and Cove deletes no file. What that does to your library
depends on how Whisparr got the old file:

- **Cove linked it**: Whisparr deletes only its own name for the file in the `.wsync` folder. The
  old file stays in your library folder. To get the space back, see
  [The old file stays after an upgrade](./troubleshooting#the-old-file-stays-after-an-upgrade).
- **Whisparr downloaded it into your library folder, and Cove did not link it**: Whisparr
  deletes the file itself, or moves it to its recycling bin if one is set. With both choices, the
  scene then holds the new file and Cove plays it.

Whisparr can give the new file the same name as the old file, for example when its file name
format has no quality in it. Then Cove adds a code in brackets to the end of the new file's name,
such as `Scene (38-100).mp4`. The old file keeps its name.

### Link new files after each Cove scan

Off by default. When on, each Cove library scan starts a background job that links the files the
scan added to the scenes Whisparr already has. A file whose scene you identify after the scan is
linked when you identify it. Scenes that Whisparr does not have are left out. Only files Cove adds
after you save the setting are linked. See
[Link new files after each Cove scan](./linking#link-new-files-after-each-cove-scan).

### Performers shown in Whisparr

Whisparr keeps each performer credited on a scene it has, but hides that performer from its
**Performers** page. This choice sets which of those performers Cove lists there. Cove lists them at
the end of each run that links a studio's or a performer's files, and soon after Whisparr reports a
file it imported. A library sync lists none. See [Performers in the linked
scenes](./linking#performers-in-the-linked-scenes).

- **Performers in scenes you have**, the default: Whisparr lists the performers in the studio's or
  performer's scenes that you have in Cove.
- **Every performer in the scenes of linked studios and performers**: Whisparr lists every performer
  in the studio's or performer's scenes that Whisparr has, also in scenes you do not have.
- **Only performers you add yourself**: Cove lists no performer. Whisparr lists only the performers
  you add or monitor.

Listed performers are not monitored, so Whisparr downloads nothing for them. Whisparr reads the
photo and details of each one. A performer that is already listed stays listed when you change the
choice. If you hide a performer that Cove listed, it stays hidden. To list it
again, make it visible in Whisparr.

## Connection

Each row shows what is stored. **Change** at its right opens the form in the row, and **Close**
closes it. The card is not shown while the connection check fails. The address and the API key are
then in the first setup step.

- **Whisparr address and API key** shows the stored address. **Save changes** in the bar at the foot
  of the page stores a change to it. Until then, the bar names what you changed, also when the row
  is closed.
- **Import webhook** shows the address Whisparr reaches Cove at. While the webhook is missing, its
  controls are in the second setup step instead.
- **[Library paths](#library-paths)** shows whether Cove found each of its library paths in
  Whisparr. Its button reads **Show** and **Hide**.

A webhook address and a path in Whisparr take effect at once, without **Save changes**. While you
have typed an address or a path that is not stored, the button beside it reads **Cancel** and drops
it.

Whisparr Sync works with Whisparr v5 only. Whisparr v5 has no release channel yet, so use a develop
build.

### Fields

| Setting              | What it does                                                                                      | Default                                | Valid values                                                                                                                                                                                            |
| -------------------- | ------------------------------------------------------------------------------------------------- | -------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr address     | The address Cove itself reaches Whisparr on.                                                      | Empty                                  | An absolute `http` or `https` URL, including the port, for example `http://whisparr:6969`. No scheme is added for you: an address without one counts as no address, and the page asks you to enter one. |
| API key              | The key Cove authenticates to that instance with. Read it from Whisparr's own Settings → General. | None stored                            | Whisparr's API key, as that instance shows it. Leave the field blank to keep the key already stored. A different address needs its key typed again.                                                     |
| Whisparr web address | Where your browser opens Whisparr. The **Open in Whisparr** links use it.                         | Empty, which uses the Whisparr address | An absolute `http` or `https` URL, including the port, for example `http://localhost:6969`.                                                                                                             |

The address is the one **Cove** reaches Whisparr on, which is not always the one your browser uses.
If Cove runs in a container, that is usually the container name and port rather than `localhost`.
Fill in **Whisparr web address** when your browser reaches Whisparr somewhere else. The **Open in
Whisparr** links and the links to Whisparr's settings pages use it, and use the Whisparr address
while it is blank. The field is behind **My browser opens Whisparr at a different address**, which
is open when a web address is stored or the Whisparr address is a name with no dot in it, such as
`whisparr`. An address without `http://` or `https://` cannot be saved. The page then says _Enter
the full Whisparr web address, with http:// or https://._

Inside the API key field, **Key stored** says a key is stored. It says nothing about whether the key
is valid. The page never shows the key itself. After Whisparr refuses a key, the pill is hidden and
the field says _Enter the API key from Whisparr's Settings → General._

### Controls

| Control          | What it does                                                                                                                                                                                                                                                                                                                |
| ---------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Test connection  | Asks the instance who it is and reports the answer. When you have changed nothing, it tests the **stored** connection and records the version the setup check names. When you have edited the address or typed a key, it tests that pair and records no version, because the instance it reaches may not be the stored one. |
| Save changes     | In the bar at the foot of the page, present only while something is unsaved. Stores every unsaved setting on this tab, and the key only if you typed one or cleared it. **Discard** beside it returns every field to what is stored.                                                                                        |
| Clear stored key | A link under the API key field. Marks the stored key for removal. It is removed when you save, not when you select this. The page says _The key is removed when you save._                                                                                                                                                  |
| Keep stored key  | Undoes **Clear stored key** before you save.                                                                                                                                                                                                                                                                                |

Editing the address or the key clears a test result, because the result described what was in the
fields when it ran. A trailing slash does not count as an edit, and neither does letter case in the
host name. Letter case in the path does. With the address edited and the key field blank, **Test
connection** is unavailable and says _Enter the Whisparr API key to test this address._ **Save
changes** is unavailable too, and says _Enter the API key for the new Whisparr address, then save._
Cove never sends a stored key to an address it was not entered for.

A failed test gives one of five answers. [Test connection fails](./troubleshooting#test-connection-fails)
says what each one means.

### Import webhook

The address Whisparr calls when it finishes an import.

**Connect** in the first setup step does this after it saves the connection. In the second setup
step, **Connect Whisparr to Cove** does it again. While it runs, the button reads **Connecting**, and
the page says _Whisparr is trying the addresses this computer has._ Cove asks Whisparr to test these
addresses, in this order:

1. The address Whisparr last reached Cove at. Before Whisparr has reached one, the address your
   browser reached Cove on.
2. Each address the computer Cove runs on has on a local network, such as `192.168.1.10`, with the
   port Cove received your request on.

Cove gives Whisparr the webhook at the first address that Whisparr reached. The step is then marked
done and says _Whisparr reaches Cove at_ and the address. Cove stores the address, so it survives a
page refresh.

If Whisparr reached none of them, Cove gives Whisparr nothing. The page says _Whisparr could not
reach Cove at these addresses:_ and lists each address with the reason, such as
`http://localhost:5073` - _the connection was refused_ or `http://192.168.1.10:5073` - _no answer_. See
[Whisparr cannot reach Cove](./troubleshooting#whisparr-cannot-reach-cove).

| Setting                            | What it does                                                                     | Default                                                                                             | Valid values                                                                                                                                        |
| ---------------------------------- | -------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| Address Whisparr can reach Cove at | The address of the computer Cove runs on, as Whisparr sees it, with Cove's port. | In the **Import webhook** row, the address Whisparr last reached Cove at. In the setup step, empty. | An absolute `http` or `https` URL. Only its scheme, host, port and path prefix are used; the route after that and the secret are always Cove's own. |

In the setup step, the field shows after Whisparr reached no address. **Add the webhook in Whisparr
yourself** shows after that and after every other failed try. In the **Import webhook** row under **Connection**,
they always show.

Behind a reverse proxy, the first address is built from the scheme and host the proxy forwards in
its `X-Forwarded-Proto` and `X-Forwarded-Host` headers, when it sends them.

The address carries no secret. The webhook secret goes in a request header instead, because proxies
and load balancers record URLs in their logs. Cove sets that header for you.

| Control                  | What it does                                                                                                                                                                                                                                                                     |
| ------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Connect Whisparr to Cove | In the second setup step, when it is still current. Has Whisparr test the addresses above and gives Whisparr the webhook at the first one it reached. Then reads Whisparr's connection list back and reports what it found there. Unavailable until the connection check passes. |
| Try this address         | Beside the address field. Has Whisparr test that address alone and gives Whisparr the webhook there if Whisparr reached it. Unavailable while the field is empty.                                                                                                                |
| Copy URL                 | Under **Add the webhook in Whisparr yourself**. Copies the webhook URL, for pasting into Whisparr yourself.                                                                                                                                                                      |
| Copy header value        | Under **Add the webhook in Whisparr yourself**. Copies the webhook secret, for the header of a webhook you add in Whisparr yourself. The page shows the header name. It shows the value only when your browser does not let Cove copy it.                                        |

Connecting twice leaves one entry: the second connection moves the existing one rather than adding
a second.

To add the webhook yourself, open **Add the webhook in Whisparr yourself**. Add a Webhook connection
in Whisparr's **Settings → Connect**. Paste the copied URL into **Webhook URL**. Under **Headers**,
add the header name the page shows, with the copied header value.

Cove also finds a Webhook connection you added in Whisparr yourself, whatever you named it, when its
**Webhook URL** goes to Cove's webhook URL. It counts as registered, and **Try this address**
updates that connection rather than adding a second.

#### What the status line says

| The page says                                 | What it means                                                                                                     |
| --------------------------------------------- | ----------------------------------------------------------------------------------------------------------------- |
| Cove has not checked the import webhook yet.  | Nothing has asked this instance. Not the same as absent.                                                          |
| Whisparr does not have Cove's import webhook. | Cove looked, and Whisparr has no webhook to Cove. Connect it in the second setup step at the top of the tab.      |
| No import yet.                                | Whisparr has the webhook. No import has arrived through it, which is what a wrong webhook URL looks like.         |
| Last import: 10 min ago.                      | The last import arrived that long ago. Whisparr's **Test** of the connection is not an import and does not count. |

The status line is in the [Status](#status) card. It shows what Cove last found in Whisparr. While
no library sync has run, the **Next** line stands in place of _No import yet._ Cove looks again when
you select **Connect Whisparr to Cove** or **Try this address**, when you test the saved connection,
and each time the setup checks run.

When Whisparr reached an address but the webhook was not saved or not confirmed, the page says why,
such as _Whisparr refused the webhook. Whisparr said:_ followed by Whisparr's own words. The sentence
stays until you try
again. See
[Whisparr refuses the registration](./troubleshooting#whisparr-refuses-the-registration).

A delivery that lands in one of the folders Cove keeps for Whisparr is given a place in your own
library first, and it is that place Cove records. Where Cove can find no place for it, the delivery
is refused. See [A file Cove did not put there](./troubleshooting#a-file-cove-did-not-put-there).

A standing note appears while deliveries carry the secret in the URL. It has no dismiss control.
See
[The page says the webhook secret is in the URL](./troubleshooting#the-page-says-the-webhook-secret-is-in-the-url).

### Library paths

The same folder can have a different path in Cove and in Whisparr, for example when each runs in its
own container. Cove finds the path in Whisparr by itself when it can. Change a path here only when
Cove asks for one, or when the path it found is wrong. A change here moves no files.

The **Library paths** row is always in the **Connection** card. Closed, it says how many of your Cove
library paths Cove found in Whisparr, such as _All found in Whisparr_ or _1 needs a path_. It opens by
itself when a path needs something from you.

![The Connection card with Library paths open, listing each Cove library path with its path in Whisparr.](./img/library-paths.jpg)

To set a path:

1. Under **Connection**, select **Show** beside **Library paths**.
2. Beside the library path, select **Change**. A library path that needs a path shows the field
   already.
3. In **Path in Whisparr**, enter the path at which Whisparr has this folder, such as `/videos`.
4. Select **Save**. Cove checks the path with Whisparr and stores it at once.
5. To use the path for scenes that are already in Whisparr, run a [library sync](#library-sync).

To let Cove find the path itself again, select **Change**, then **Remove this path**.

The list has one line for each Cove library path, with **Path in Cove** and **Path in Whisparr**:

| The line says                    | What it means                                                                                                                                                            |
| -------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| A path                           | Whisparr has your files at this path. **Set by you** marks a path you entered.                                                                                           |
| Not found, no path needed        | Cove did not find this folder in Whisparr, and no root folder in Whisparr needs it. Set a path only if Whisparr uses this folder.                                        |
| No scanned video, no path needed | Cove has scanned no video in this folder yet, and nothing needs it.                                                                                                      |
| **Needs a path**                 | Cove found this folder at no path in Whisparr, or at more than one. Enter the right path. **Paths Cove tried** lists what Cove asked Whisparr about.                     |
| **Needs a scanned video**        | Cove has no scanned video in this folder to look for in Whisparr. Add one video to it and scan the library, then select **Check again**. A path you type would not help. |
| Cove could not read this path.   | Whisparr did not answer. Check that Whisparr is running, then select **Check again**.                                                                                    |
| No longer a Cove library path    | You set a path for a folder that is not a library path in Cove any more. Select **Remove this path**.                                                                    |

If Whisparr does not have your files at the path you enter, nothing is stored and the line says, for
example, _Whisparr does not have this folder's files at /videos. Check the path and save again._

While a **Root folder** check fails because a path is missing, the setup steps are on screen. Step 3
then holds the same fields, under **Library paths that need a path in Whisparr**.

### Which root folder an add uses

When you add a studio, a performer or a scene, Cove looks at where its files are. It uses the Whisparr
root folder that holds most of them. A studio or performer with no files goes to the first root folder
that Whisparr can open.

Cove adds nothing, and says why, in two cases:

- **Cove does not know the path of that library path in Whisparr.** Enter it under
  [Library paths](#library-paths).
- **Whisparr has no root folder for that library path.** The message names the path, such as _Whisparr
  has no root folder for /videos. Add one in Whisparr's Settings → Media Management._

## Library sync

Adds the scenes you have to Whisparr and links your files to them. Whisparr then does not show them
as missing. Nothing in this card is stored as a setting. The card is not shown while the Whisparr
connection check fails.

Before a count, the card shows only **Count what would sync** and when a sync last finished. After a
count, it shows the figures and the other controls. Until setup is finished, **Sync library to
Whisparr** is unavailable and names the check that failed, such as _Unavailable until the Import
webhook check passes._

| Control                              | What it does                                                                                                                                                                                                                                                                                           |
| ------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Count what would sync                | Counts your scenes as **Not yet in Whisparr**, **Already in Whisparr** and **Skipped, no StashDB ID** (or ThePornDB). Under **Already in Whisparr**, it says how many have no file recorded. Once a count exists it reads **Count again**. Unavailable while Cove checks the setup or cannot check it. |
| Also monitor your scenes in Whisparr | Shown once setup is finished and a count found identified scenes. Off each time the page loads. When on, the sync also monitors each scene it adds or finds. Whisparr may then download better copies of them, if the quality profile allows upgrades.                                                 |
| Sync library to Whisparr             | Shown once a count exists. Available once every [setup check](#setup-check) passes. Unavailable while a count runs. Asks you to confirm, then runs in the background. Its progress is in **Settings → Operations → Jobs**. Nothing is downloaded.                                                      |

The card shows how old the count is, such as _Last count: 5 min ago._ A count that could not finish
says so, until you count again or start a sync. While the sync runs, the card shows only _The sync
is running. Its progress is in Settings → Operations → Jobs._ Cove counts again when the sync ends.
If that count cannot finish, the figures stay and the card says _These figures are from before the
last sync._ When the sync ends, the card states its [result](#what-the-sync-result-says), such as
_120 scenes added, 30 already in Whisparr, 4 refused by Whisparr._ If the sync stops before it can
state a result, the card says _The job stopped before it finished. The reason is in Settings →
Operations → Jobs._ When Whisparr stops answering during the sync, see [A job ends with Whisparr
stopped answering](./troubleshooting#a-job-ends-with-whisparr-stopped-answering). A count is kept
for a day, or until Cove restarts.

Beside the buttons, the page says why **Sync library to Whisparr** is unavailable. Before a count,
**Last sync** says when a sync last finished. A sync that could not reach Whisparr does not change
it. It is cleared when you save a different Whisparr address.

A scene you excluded in Whisparr is left out of the sync and stays excluded. The result counts it,
such as _120 scenes added, 2 excluded in Whisparr._ The count above does not know about exclusions
and shows it under **Not yet in Whisparr**. A scene Whisparr excluded itself because of its release
date is added, even if you excluded one of its performers or tags in Whisparr. When Whisparr already
has a scene you excluded, **Also monitor your scenes in Whisparr** does not monitor it, and the
result counts it as _not monitored_.

A video is skipped when it has no ID in Cove from Whisparr's metadata source, StashDB or ThePornDB,
because Cove tells Whisparr which scene a video is by that ID. When the count skips any video, the
skipped figure says so and offers **Show these videos**. Select it to open them in the **Tagger**
view of Cove's Videos page. Add IDs from that source to them there, then select **Count again**.
The list also shows a video whose ID is stored under a different spelling of the source's address,
which the count did not skip.

[Link the files you already own](./linking#starting-the-run-that-finishes-the-job) says when to run
it again.

### What the sync result says

The result first counts the scenes, then the linked files. A figure that is zero is left out. When
no scene was added, the result starts with _Nothing was added._, or with _0 scenes added_ when Whisparr
gave no answer for some.

| Figure                    | What it counts                                                                                                                               |
| ------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------- |
| scenes added              | Scenes Whisparr did not have.                                                                                                                |
| already in Whisparr       | Scenes Whisparr had. Cove links their files.                                                                                                 |
| moved to another folder   | Scenes Whisparr had, for which Cove changed the folder in Whisparr to the one Cove keeps for the scene in `.wsync`. None of your files move. |
| excluded in Whisparr      | Scenes on Whisparr's exclusion list. They stay excluded.                                                                                     |
| refused by Whisparr       | Scenes Whisparr did not accept. The reason is in Whisparr, under **System → Log Files**.                                                     |
| not confirmed by Whisparr | Scenes for which Whisparr gave no answer. Whisparr can have added them. Run the sync again.                                                  |
| not added to Whisparr     | Scenes in a library path that has no Whisparr root folder. See below.                                                                        |
| monitored, not monitored  | With **Also monitor your scenes in Whisparr** on: the scenes that are monitored now, and the ones that are not.                              |

**A sync does not add a scene whose files are outside every Whisparr root folder.** Whisparr would
copy such files instead of linking them, and your library would use the space twice. The result
names the library path, such as _Whisparr has no root folder for /videos. Add one in Whisparr's
Settings → Media Management._ Add the root folder in Whisparr, then run the sync again. To leave
those scenes out of Whisparr, do nothing.

[What a run tells you](./linking#what-a-run-tells-you) explains the figures about the linked files.

## Who can open and change these settings

Cove's owner account can do everything here. Any other account needs these Cove permissions in
its role:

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
- The `.wsync` folders stay in your library paths. Whisparr reads the files you linked through them, so
  keep them while you use Whisparr with this library. They take no extra disk space.
- If Cove turned Whisparr's **Rename Movies**, **Rename Scenes** or **Automatically Rename Folders and
  Files** off, they stay off. Turn them on in Whisparr's **Settings → Media Management** if you want
  them.

To also remove the API key and the webhook connection:

1. On this tab, under **Connection**, select **Change** beside **Whisparr address and API key**,
   then select **Clear stored key**.
2. Select **Save changes**.
3. In Whisparr, go to **Settings → Connect** and select **Cove Whisparr Sync**.
4. Select **Delete**, then select **Delete** in the confirmation.
5. In Cove, go to **Settings → Extensions → Installed Extensions**.
6. Beside **Whisparr Sync**, select **Uninstall**, then select **Uninstall** in the confirmation.

The webhook secret has no control on this tab, so it stays in Cove's database.
