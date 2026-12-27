---
id: linking
title: Link the files you already own
sidebar_position: 3
---

Linking tells Whisparr which scenes you already have. Cove gives each of your files a second name, a
hard link, in a folder it keeps for the scene, and tells Whisparr the scene is there. None of your
files are copied, renamed or moved. When Whisparr renames, upgrades or deletes a scene's file, it acts
on the second name, never on your file.

## When files are linked

| What starts it                                                                                 | What it links                                                             |
| ---------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------- |
| [Sync library to Whisparr](./settings#library-sync)                                            | Your whole library. It first adds the scenes Whisparr does not have.      |
| [Add my scenes](./monitoring#add-my-scenes)                                                    | One studio or performer. It first adds the scenes Whisparr does not have. |
| [Link my files](./monitoring#link-my-files), adding a studio or performer, or monitoring it    | One studio or performer. Only the scenes Whisparr already has.            |
| [Link my file](./scenes#when-whisparr-does-not-have-your-file) on a scene's **Whisparr** tab   | One scene.                                                                |
| [Link new files after each Cove scan](#link-new-files-after-each-cove-scan), if you turn it on | The files a Cove scan added. Only the scenes Whisparr already has.        |
| [A download, while Renamer is on](#link-new-downloads-while-renamer-is-on)                     | The downloaded file.                                                      |

Cove matches a file to a Whisparr scene by the video's ID from the metadata source Whisparr uses,
StashDB or ThePornDB.

## Pass the setup check first

Nothing is linked while a [setup check](./settings#setup-check) fails. Three checks are about linking:

- **File renaming**: Whisparr's **Automatically Rename Folders and Files** must be off. With it on,
  Whisparr moves the second names out of the folders Cove made for them. **Turn it off** on the check
  turns it off.
- **Hard links**: Whisparr's **Use Hardlinks instead of Copy** must be on. With it off, Whisparr copies
  every file in full. **Turn it on** on the check turns it on.
- **Library write access**: Cove must be able to write in each library path that Whisparr uses.

Whisparr also needs a root folder for the files. A library sync does not add a scene whose files are
outside every root folder. See [What the sync result says](./settings#what-the-sync-result-says).

## Do not rename linked scenes in Whisparr

Do not use Whisparr's **Rename Files** or **Preview Rename** on a scene Cove linked. Cove cannot block
it.

They move the second name out of the folder Cove keeps for it. Cove's next scan can then list it as a
second file of the same video. Cove links the scene again, but leaves the moved name, because it never
deletes a name it did not make. If a scene is not linked yet, they rename your own file.

To rename files you own, use the [Renamer extension](/extensions/renamer).

## Who names a new download

**Rename Movies** and **Rename Scenes**, in Whisparr's **Settings → Media Management**, decide the
name of each new download. They do not rename the files you already own.

- **Without the Renamer extension**, the two settings are yours. With them off, a download keeps its
  release name.
- **With the Renamer extension on**, Cove turns the two settings off, because Renamer names your
  files. A download keeps its release name until Renamer renames it. Renamer does that by itself only
  while its **Auto-rename on update** is on, which is off by default. See [Rename
  automatically](/extensions/renamer/how-to/rename-automatically).

When you turn Renamer off, you can have Cove turn the settings on again. See [Whisparr's own file
renaming](./settings#whisparrs-own-file-renaming).

## What appears in your library paths

At the top of each library path with linked files, Cove makes one folder named `.wsync`. It holds one
folder for each scene, and in it one second name for each of your files:

```text
/data/
├── Northwind Films/
│   └── Harbour Lights.mp4
└── .wsync/
    └── <scene ID>/
        └── 38-200000007e4de.mp4
```

- A second name takes no disk space. It is another name for the same file.
- Cove's library scan skips the folder, so nothing in it shows as a duplicate.
- Whisparr shows this path for the file, not the path Cove shows. The name does not change when you
  rename your file.
- If you delete the file in Whisparr, only the second name goes. Your file stays, and the next run
  links it again.
- When Whisparr downloads a better file for a linked scene, the file goes in this folder too, and Cove
  gives it a name in your library.

## When you rename, move or delete a file

- **You rename it, or move it on the same drive.** Do nothing. The second name follows the file.
- **You move it to another drive.** The next run links it on the new drive. The second name on the old
  drive keeps the space until the next library sync removes it.
- **You delete it.** The second name keeps the space until the next [library
  sync](./settings#library-sync) removes it. **Link my files** does not remove it.
- **You replace it with another file for the same scene.** The next **Link my files** run gives
  Whisparr the new file.

If Whisparr downloaded the file into `.wsync`, no run removes the name Whisparr gave it there. Delete
the file in Whisparr to get the space back.

## What a run tells you

| Figure                        | What it counts                                                                                                     |
| ----------------------------- | ------------------------------------------------------------------------------------------------------------------ |
| files linked                  | Your files that have their second name, from this run or an earlier one.                                           |
| imported by Whisparr          | Files Whisparr now has. A file it already had counts too.                                                          |
| folders created               | Folders Cove made in `.wsync`, one for each scene.                                                                 |
| refused by Whisparr           | Scenes that Whisparr did not move to the folder with the second names.                                             |
| not confirmed by Whisparr     | Scenes that Whisparr gave no clear answer about.                                                                   |
| not imported                  | Files Whisparr did not take.                                                                                       |
| links removed                 | Second names a library sync removed, because you deleted the file or moved it to another drive.                    |
| waiting for a later job       | Second names of deleted files that changed in the last hour. A later library sync removes them.                    |
| performers listed in Whisparr | Performers Cove made visible in Whisparr. See [Performers in the linked scenes](#performers-in-the-linked-scenes). |

A figure that is zero is left out, except **imported by Whisparr**. The run also names each kind of
file it left out. See [A job says some files were not
linked](./troubleshooting#a-job-says-some-files-were-not-linked).

Whisparr needs several minutes to read the scenes of a large studio or performer you just added.
**Link my files** waits for that, and says _Waiting for Whisparr to finish reading this studio's scene
list._ A library sync does not wait, so it can import fewer files than it linked.

## Starting the run that finishes the job

After a library sync, Whisparr can still be reading scene lists. To give it the rest of the files:

1. On the settings tab, under **Library sync**, select **Count again**.
2. If **Already in Whisparr** says that some entries have no file recorded, select **Sync library to
   Whisparr** again.

## Performers in the linked scenes

A run for a studio or performer ends with one more step: Cove shows the performers of its scenes on
Whisparr's **Performers** page. Whisparr does not monitor them. [Performers shown in
Whisparr](./settings#performers-shown-in-whisparr) sets which ones. Cove does the same for the
performers of each scene Whisparr imports.

A library sync, **Link my file** and the job after a Cove scan do not show performers. To show them,
select **Link my files** on the studio or performer.

## Link new files after each Cove scan

Until a file is linked, Whisparr shows its scene as missing, and a monitored scene downloads again.
To link the files Cove adds from now on:

1. Open the **Whisparr Sync** settings tab.
2. Under **Settings**, turn on **Link new files after each Cove scan**.
3. Select **Save changes** in the bar at the foot of the page.

After each scan that added files, Cove starts the job **[Whisparr Sync] Link the files a Cove scan
added**. It adds no scene to Whisparr and downloads nothing.

- The job links a file only when Cove has identified its scene and Whisparr already has that scene.
  When you identify the scene later, the job starts again and links the file.
- If you correct an ID that the scene already had, the job can miss it. Select **Link my file** on the
  scene's **Whisparr** tab.
- One job takes at most 1,000 new files and 1,000 newly identified scenes. The job after the next scan
  takes the rest.
- If the job says _Whisparr's answer about some scenes could not be read, so the job stopped. The job
  after the next scan tries their files again._, you do not have to do anything. After three scans,
  the job skips a scene that still stops it and goes on. Cove's log names the scene. Select **Link my
  file** on it.
- If Whisparr does not answer about a whole library path, the third job skips the new files in it and
  says _Nothing under \<folder\> was linked: …_ Run **Link my files** on their studios.

## Link new downloads while Renamer is on

If Renamer renamed a download before it was linked, Whisparr would lose the file and download it
again. So while Renamer is on, Cove links each download first, in the job **[Whisparr Sync] Link new
downloads**. Renamer then renames it, if its **Auto-rename on update** is on. There is nothing to turn
on.

- If Whisparr stops answering, Cove tries again later, up to three times.
- If Whisparr did not take the file, or you cancel the job while it runs, the download is not renamed
  automatically. Select **Link my files** on its studio or performer before you rename it yourself.
- While a [setup check](./settings#setup-check) fails, Cove waits, and links the downloads after the
  check passes. If Cove restarts before that, use **Link my files**.
