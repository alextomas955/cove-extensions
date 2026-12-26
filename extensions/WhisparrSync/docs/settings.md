---
id: settings
title: Settings reference
sidebar_position: 7
---

Every setting on the **Whisparr Sync** tab, under **Settings → Extensions → Whisparr Sync**. The tab
shows these cards, from top to bottom:

- **Set up Whisparr Sync** while a [setup check](#setup-check) fails, or **[Status](#status)** when
  every check passes.
- **[Settings](#settings)**: what Whisparr Sync does.
- **[Connection](#connection)**: where Cove and Whisparr reach each other.
- **[Library sync](#library-sync)**: adds the scenes you have to Whisparr.

Before you connect, the tab shows only the setup steps. While the connection check fails, it shows the
setup steps and **Settings**. A notice about [Whisparr's own file
renaming](#whisparrs-own-file-renaming) and the [files that did not reach your
library](#files-that-did-not-reach-your-library) come first when there are any.

## Setup check

Setup has three steps:

1. **Connect to Whisparr**: enter the [address and the API key](#fields), then select **Connect**.
   Cove tests them before it saves them. Connecting downloads nothing.
2. **Let Whisparr tell Cove about downloads**: **Connect** does this step too. If it is not done,
   select **Connect Whisparr to Cove**. See [Import webhook](#import-webhook).
3. **Check folders and Whisparr settings**: the step lists each check that fails or warns, with what
   to change. After you change something, select **Check again**.

If a check fails later, the steps come back. When the connection fails, the card is titled **Whisparr
Sync has stopped**.

**Every action that changes Whisparr is unavailable while a check fails.** It names the check
that failed. The settings, the badges and the lists still work, and so do **Count what would sync** and
the imports from Whisparr.

Cove keeps a check result for up to one minute. **Check again** checks everything now.

### Status

When no check fails, the **Status** card takes the place of the steps. It is titled _Connected to
Whisparr_ and the version. It shows:

- **Last import**: when the last import reached Cove. See [What the status line
  says](#what-the-status-line-says).
- **Next: add the scenes you have to Whisparr.** until the first [library sync](#library-sync).
- Each check marked **Warning**. A warning blocks nothing.
- What Whisparr itself reports, such as **Whisparr reports 2 messages**.
- The checks that passed and when they ran, such as **9 checks passed 12 min ago**. Select the line to
  list them.

The card does not run the checks by itself. Select **Check again** to see whether Whisparr still
answers.

### Messages from Whisparr

These are the messages Whisparr shows under **System → Status**, for example about an indexer that
keeps failing. Select the line to read them. They block nothing in Whisparr Sync. Fix them in Whisparr.

A message that names **Cove Whisparr Sync** is about the import webhook. See [Whisparr cannot reach
Cove](./troubleshooting#whisparr-cannot-reach-cove).

### The checks

| Check                                          | Passes when                                                                                                                                                               |
| ---------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Whisparr connection                            | Whisparr answers at the stored address, accepts the API key and is Whisparr v5.                                                                                           |
| Metadata source                                | Whisparr reports StashDB or ThePornDB as its scene metadata source.                                                                                                       |
| Cove metadata server (warns only)              | Cove has a metadata server, with an API key, for the source Whisparr uses.                                                                                                |
| Root folder, one row per Whisparr root folder  | The root folder is one of Cove's library paths, or a folder inside one.                                                                                                   |
| File renaming                                  | Whisparr's **Automatically Rename Folders and Files** is off. While the Renamer extension is on, this check also warns when **Rename Movies** or **Rename Scenes** is on. |
| Hard links                                     | Whisparr's **Use Hardlinks instead of Copy** is on.                                                                                                                       |
| Library write access, one row per library path | Cove can write a file in the library path and give it a second name. Only for library paths that Whisparr uses.                                                           |
| Import webhook                                 | Whisparr has Cove's import webhook.                                                                                                                                       |
| Monitor New Items (warns only)                 | Whisparr's **Monitor New Items** is on.                                                                                                                                   |

[A setup check fails](./troubleshooting#a-setup-check-fails) says how to fix each check. **File
renaming** and **Hard links** have a button, **Turn it off** or **Turn it on**, that changes the
setting in Whisparr for you.

### Whisparr's own file renaming

Whisparr can rename files, and so can the Renamer extension. While Renamer is on, Cove turns three
settings off in Whisparr's **Settings → Media Management**: **Rename Movies**, **Rename Scenes** and
**Automatically Rename Folders and Files**. A notice on this tab, _Renamer names your files_, says
which. Select **Dismiss** to remove it.

When you turn Renamer off, the notice says _Renamer is off_ within a minute and has two buttons:

- **Turn on Whisparr's renaming** turns **Rename Movies** and **Rename Scenes** on again, if Cove
  turned them off.
- **Leave it off** changes nothing.

**Automatically Rename Folders and Files** must stay off, with or without Renamer. When you save a
different Whisparr address, Cove forgets what it turned off. See [Who names a new
download](./linking#who-names-a-new-download).

## Whisparr on your dashboard

The **Whisparr Sync** widget shows Whisparr's queue and the last import on Cove's home page. To add
it:

1. On Cove's home page, select **Customize**.
2. Select **Add Widget**.
3. Select **Whisparr Sync**.
4. Select **Done**.

**Queue** is how many items are in Whisparr's download queue. **Last import** is when the last import
reached Cove. A value reads **Could not read** when Cove could not read it.

A notice takes the place of the values while Whisparr Sync cannot work:

| The widget says                     | What to do                                                                    |
| ----------------------------------- | ----------------------------------------------------------------------------- |
| Whisparr is not connected           | Select **Open settings** and connect Whisparr.                                |
| Whisparr Sync setup is not finished | The notice names the check to fix first. Select **Open settings** and fix it. |
| Cove could not reach Whisparr       | Check that Whisparr is running, then select **Try again**.                    |

## Files that did not reach your library

The card _Cove did not import these files from Whisparr_ is at the top of the tab when there are such
files. It lists them by reason. [Files that did not reach your
library](./troubleshooting#files-that-did-not-reach-your-library) says what to do for each reason.

**Dismiss all** asks you to confirm, then clears the card. No file is deleted.

### Try a file again

Fix the reason first. Then select **Try again** beside the file.

- If Cove imports the file, it leaves the card, and the page says that it _is in your Cove library._
- If not, the file stays under the reason Cove found this time, with _Cove tried again and could not
  import this file._
- If the page says _Cove needs a metadata server to import this file. Add one in Settings → Data
  Sources & Data → Metadata Servers._, add the server, then select **Try again**.
- _Cove cannot try this file again._ stands in place of the button when Whisparr sent no ID for the
  scene, or when the path is longer than 512 characters. Import the file yourself, then select
  **Dismiss all**.
- An ID that you add to the scene in Whisparr later does not help. Cove uses the ID that Whisparr sent
  with the file.

## Settings

A change is stored when you select **Save changes** in the bar at the foot of the page. **Discard**
puts back what is stored.

![The Settings card: quality profile, what happens when Whisparr replaces a file, linking after a scan, and which performers show in Whisparr.](./img/settings.jpg)

### Quality profile

The Whisparr profile Cove gives to each studio, performer and scene it adds. It decides which files
Whisparr accepts and when it replaces a file with a better one.

- **Default**: the first profile in Whisparr, marked _(default)_.
- **Valid values**: any quality profile in Whisparr. You edit them there, under **Settings →
  Profiles**.

What is already in Whisparr keeps its profile. If you delete the chosen profile in Whisparr, the list
says _no longer in Whisparr_, and Cove adds nothing until you choose another one.

### When Whisparr replaces a file

What happens to a scene in Cove when Whisparr delivers a new file for it:

- **Keep both files**, the default: the scene holds both files and plays the old one. To play the new
  one, open the scene's **File Info** tab and select **Set as primary** on it, then again in the
  dialog.
- **Keep only the new file**: the scene holds and plays only the new file.

Cove deletes no file. What Whisparr does to the old file depends on where it came from:

- **Cove linked it**: Whisparr deletes only its second name. The old file stays in your library folder
  and uses space. See [The old file stays after an
  upgrade](./troubleshooting#the-old-file-stays-after-an-upgrade).
- **Whisparr downloaded it, and Cove did not link it**: Whisparr deletes it, or moves it to its
  recycling bin. The scene then plays the new file with both choices.

When both files would have the same name, Cove adds a code to the new one, such as
`Scene (38-100).mp4`.

### Link new files after each Cove scan

Off by default. When on, a job after each Cove library scan links the files the scan added to the
scenes Whisparr already has. See [Link new files after each Cove
scan](./linking#link-new-files-after-each-cove-scan).

### Performers shown in Whisparr

Whisparr hides the performers of its scenes from its **Performers** page until you add them. Cove can
show them there when it links a studio's or performer's files, and when Whisparr imports a file:

- **Performers in scenes you have**, the default.
- **Every performer in the scenes of linked studios and performers**, also in scenes you do not have.
- **Only performers you add yourself**: Cove shows none.

Whisparr downloads nothing for a performer it only shows. If you hide one that Cove showed, it stays
hidden. A performer already shown stays shown when you change the choice. See [Performers in the linked
scenes](./linking#performers-in-the-linked-scenes).

## Connection

**Change** at the right of a row opens its form. The card is not shown while the connection check
fails. The address and the API key are then in the first setup step.

### Fields

**Whisparr address and API key** has these fields. They are stored when you select **Save changes** in
the bar at the foot of the page.

| Setting              | What it does                                                            | Default                                | Valid values                                                                                  |
| -------------------- | ----------------------------------------------------------------------- | -------------------------------------- | --------------------------------------------------------------------------------------------- |
| Whisparr address     | The address Cove reaches Whisparr on.                                   | Empty                                  | An address with `http://` or `https://` and the port, such as `http://whisparr:6969`.         |
| API key              | Lets Cove use Whisparr. Copy it from Whisparr's **Settings → General**. | None stored                            | Whisparr's API key. Leave it blank to keep the stored key. A new address needs the key again. |
| Whisparr web address | Where your browser opens Whisparr. The links to Whisparr use it.        | Empty, which uses the Whisparr address | An address with `http://` or `https://` and the port, such as `http://localhost:6969`.        |

If Cove runs in a container, `localhost` is that container. Use Whisparr's container name or the
computer's IP address, and enter the address your browser uses in **Whisparr web address**. That field
is under **My browser opens Whisparr at a different address**.

- **Test connection** tests what is in the fields. [Test connection
  fails](./troubleshooting#test-connection-fails) says what each answer means.
- **Key stored** in the API key field says that a key is stored. The page never shows the key.
- **Clear stored key** removes the key when you save. **Keep stored key** undoes that before you save.

### Import webhook

The webhook is how Whisparr tells Cove that it imported a file. **Connect** sets it up: Whisparr tries
the address your browser uses for Cove, then each address of the computer Cove runs on. Cove gives
Whisparr the webhook at the first one that works.

| Setting                            | What it does                                        | Default                                    | Valid values                                                                              |
| ---------------------------------- | --------------------------------------------------- | ------------------------------------------ | ----------------------------------------------------------------------------------------- |
| Address Whisparr can reach Cove at | The address of Cove, as Whisparr sees it, and port. | The address Whisparr last reached Cove at. | An address with `http://` or `https://` and the port, such as `http://192.168.1.10:5073`. |

To change the address:

1. Under **Connection**, select **Change** beside **Import webhook**.
2. In **Address Whisparr can reach Cove at**, enter the address.
3. Select **Try this address**. It takes effect at once, when Whisparr can reach it.

In the second setup step, the field shows only after Whisparr could not reach Cove. See [Whisparr
cannot reach Cove](./troubleshooting#whisparr-cannot-reach-cove).

To add the webhook yourself:

1. Open **Add the webhook in Whisparr yourself**.
2. In Whisparr, go to **Settings → Connect** and add a **Webhook** connection.
3. Select **Copy URL**, and paste the URL into **Webhook URL**.
4. Under **Headers**, add the header name the page shows. Select **Copy header value**, and paste it
   as the value.

Connecting again changes the webhook Whisparr has. It does not add a second one.

#### What the status line says

| The page says                                 | What it means                                                                                                                                                                          |
| --------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Cove has not checked the import webhook yet.  | Select **Check again**.                                                                                                                                                                |
| Whisparr does not have Cove's import webhook. | Select **Connect Whisparr to Cove** in the second setup step.                                                                                                                          |
| No import yet.                                | Whisparr has the webhook, and no import has arrived. If Whisparr did import something, see [A download does not appear in Cove](./troubleshooting#a-download-does-not-appear-in-cove). |
| Last import: 10 min ago.                      | The last import arrived that long ago. Whisparr's **Test** does not count.                                                                                                             |

Other messages are in [Whisparr refuses the
registration](./troubleshooting#whisparr-refuses-the-registration) and [The page says the webhook
secret is in the URL](./troubleshooting#the-page-says-the-webhook-secret-is-in-the-url).

### Library paths

The same folder can have a different path in Cove and in Whisparr, for example when each runs in its
own container. Cove finds the path in Whisparr by itself when it can. Change a path only when Cove asks
for one or found the wrong one. A change here moves no files.

![The Connection card with Library paths open, listing each Cove library path with its path in Whisparr.](./img/library-paths.jpg)

1. Under **Connection**, select **Show** beside **Library paths**.
2. Beside the library path, select **Change**. A path that Cove needs shows the field already.
3. In **Path in Whisparr**, enter the path at which Whisparr has this folder, such as `/videos`.
4. Select **Save**. Cove checks the path with Whisparr and stores it at once.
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

There is no setting for this. Cove adds a studio, performer or scene in the Whisparr root folder that
holds most of its files. One with no files goes to the first root folder Whisparr can open.

Cove adds nothing, and says why, in two cases:

- **Cove does not know the path of the folder in Whisparr.** Enter it under [Library
  paths](#library-paths).
- **Whisparr has no root folder for the files.** Add one in Whisparr's **Settings → Media
  Management**.

## Library sync

Adds the scenes you have to Whisparr and links your files to them, so Whisparr does not show them as
missing. It downloads nothing, unless you also monitor the scenes.

1. Select **Count what would sync**. The card then shows how many of your scenes are **Not yet in
   Whisparr**, **Already in Whisparr** and **Skipped, no StashDB ID** (or ThePornDB).
2. Optional: turn on **Also monitor your scenes in Whisparr**. Whisparr can then download better copies
   of them, if the quality profile allows upgrades. It is off each time you open the page.
3. Select **Sync library to Whisparr**, then confirm.

The sync runs as a job. Its progress is in **Settings → Operations → Jobs**, where the linking counts
as one more item. When it ends, the card shows the [result](#what-the-sync-result-says).

- A skipped video has no ID from the metadata source Whisparr uses. Select **Show these videos** to
  open them in the **Tagger** view, add the IDs, then select **Count again**.
- A scene you excluded in Whisparr stays excluded. The count shows it under **Not yet in Whisparr**.
- A scene Whisparr excluded by itself because of its release date is added.
- If the card says _Cove could not finish the count. Try again._ or _The job stopped before it
  finished._, the reason is in **Settings → Operations → Jobs**.
- After a first sync, run it again to link the rest of the files. See [Starting the run that finishes
  the job](./linking#starting-the-run-that-finishes-the-job).

### What the sync result says

The result counts the scenes, then the linked files, such as _120 scenes added, 30 already in Whisparr,
4 refused by Whisparr._ A figure that is zero is left out.

| Figure                    | What it counts                                                                                                      |
| ------------------------- | ------------------------------------------------------------------------------------------------------------------- |
| scenes added              | Scenes Whisparr did not have.                                                                                       |
| already in Whisparr       | Scenes Whisparr had. Cove links their files.                                                                        |
| moved to another folder   | Scenes Whisparr had, which Cove pointed to their folder in `.wsync`. None of your files move.                       |
| excluded in Whisparr      | Scenes on Whisparr's exclusion list. They stay excluded.                                                            |
| refused by Whisparr       | Scenes Whisparr did not accept. The reason is in Whisparr, under **System → Log Files**.                            |
| not confirmed by Whisparr | Scenes for which Whisparr gave no answer. Whisparr can have added them. Run the sync again.                         |
| not added to Whisparr     | Scenes in a library path that has no Whisparr root folder. Whisparr would copy their files instead of linking them. |
| monitored, not monitored  | With **Also monitor your scenes in Whisparr** on: the scenes that are monitored now, and the ones that are not.     |

For _not added to Whisparr_, the result names the library path. Add a root folder for it in Whisparr,
then run the sync again. To keep those scenes out of Whisparr, do nothing.

[What a run tells you](./linking#what-a-run-tells-you) explains the figures about the linked files.

## Who can open and change these settings

Cove's owner account can do everything here. Any other account needs these permissions in its role:

| To do this                                                                   | The role needs                                                       |
| ---------------------------------------------------------------------------- | -------------------------------------------------------------------- |
| See Whisparr Sync anywhere in Cove.                                          | Permission to view extensions (`extensions.read`).                   |
| Open this tab.                                                               | Permission to change application settings (`system.settings.write`). |
| Read what Whisparr has, on this tab, the dashboard, and in the rest of Cove. | The **Videos** view permission (`videos.read`).                      |
| Save this tab, and use any control that changes Whisparr.                    | Permission to configure extensions (`extensions.configure`).         |

No default Viewer or Member role has `system.settings.write` or `extensions.configure`.

## Uninstall Whisparr Sync

Cove keeps an extension's data when you uninstall it. To also remove the API key and the webhook:

1. On this tab, under **Connection**, select **Change** beside **Whisparr address and API key**, then
   select **Clear stored key**.
2. Select **Save changes**.
3. In Whisparr, go to **Settings → Connect** and select **Cove Whisparr Sync**.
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
