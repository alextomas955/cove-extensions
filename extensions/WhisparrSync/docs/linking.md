---
id: linking
title: Link the files you already own
sidebar_position: 3
---

Cove gives each file you own a second name in a folder it keeps for that scene or studio, and tells
Whisparr the entry lives there. When Whisparr renames, upgrades or deletes a scene's file, it acts
on that second name, never on a file of yours. Nothing is copied, nothing of yours is renamed, and
none of your files move.

This runs when you select **Link my files** or **Add my scenes** on a studio or a performer, when
you add one to Whisparr from its **Missing** tab, when you turn monitoring on, and as part of **Sync
library to Whisparr** on the **Whisparr Sync** settings tab. **Link my file** on a scene's
**Whisparr** tab does it for one scene. It also runs after each Cove library scan, if you turn that
on. See [Link new files after each Cove scan](#link-new-files-after-each-cove-scan). While the
Renamer extension is on, it also runs for each file Whisparr downloads into your library. See [Link
new downloads while Renamer is on](#link-new-downloads-while-renamer-is-on).

**Link my files** and the runs that start when you add a studio or performer or turn monitoring on
hand over only the scenes Whisparr already has. A run that starts with an add first waits for
Whisparr to read in the entity's scenes. Cove finds each of the studio's or performer's scenes by
its ID in the metadata source Whisparr uses, StashDB or ThePornDB, and never adds a scene to
Whisparr. A library sync and **Add my scenes** first add the scenes Whisparr does not have yet.

A file can be linked only where Whisparr has a root folder. A library sync does not add a scene
whose files are outside every Whisparr root folder, because Whisparr would copy those files instead
of linking them. The result says so and names the library path. See [What the sync result
says](./settings#what-the-sync-result-says).

## Pass the setup check first

**Link my files**, turning monitoring on and a library sync are unavailable while a check in the
[setup check](./settings#setup-check) fails. The top of the **Whisparr Sync**
settings tab lists each check that fails. Three of its checks govern linking:

- **File renaming**: Whisparr's **Automatically Rename Folders and Files** must be off. With it on,
  Whisparr moves the second names out of the folders Cove made for them each time it refreshes a
  scene. **Turn it off** on the check turns it off. While the Renamer extension is on, Cove does
  that by itself. **Rename Movies** and **Rename Scenes** are different settings. See [Who names a
  new download](#who-names-a-new-download).
- **Hard links**: Whisparr's **Use Hardlinks instead of Copy** must be on. With it off, Whisparr
  copies every file in full and your library uses twice the disk. **Turn it on** on the check turns it
  on.
- **Library write access**: Cove must be able to write in each library path that matches a Whisparr root
  folder, and give a file a second name there.

A run checks the setup again when it starts. If a check fails then, the run sends nothing to
Whisparr, builds no folder and makes no second name.

## Do not rename linked scenes in Whisparr

Do not use Whisparr's **Rename Files** or **Preview Rename** on a scene whose file Cove linked, on
the scene's own page, from a list or from a studio or performer. This applies to everyone, whether
Whisparr's rename settings are on or off. Cove cannot block it.

They do not rename your file. They move its second name out of `.wsync`, into a folder and a name
that Whisparr makes up. Cove's next scan can then list that name as a second file of the same
video. The next linking run makes a new second name in `.wsync`, but it leaves the extra one where
Whisparr put it, because Cove never deletes a name it did not make.

If Whisparr has a scene at your own file, because no linking run has reached it yet, both rename your
file itself.

To rename files you own, use the [Renamer extension](/extensions/renamer).

## Who names a new download

**Rename Movies** and **Rename Scenes**, in Whisparr's **Settings → Media Management**, decide the
name of each file Whisparr downloads from then on. They do not rename the files you already own.

- **Without the Renamer extension**, the two settings are yours to choose. With them on, a new
  download arrives in your library under the name Whisparr gives it. With them off, it keeps its
  release name.
- **With the Renamer extension on**, Renamer names your files. Cove turns the two settings off in
  Whisparr, and the settings tab says so. A new download keeps its release name until Renamer
  renames it. Renamer does that on its own only while its **Auto-rename on update** is on, which is
  off by default. See [Rename automatically](/extensions/renamer/how-to/rename-automatically). Cove
  links the download first. See
  [Link new downloads while Renamer is on](#link-new-downloads-while-renamer-is-on).

Cove turns the settings off when you connect Whisparr, when you select **Check again**, soon after
you turn Renamer on, and every 15 minutes after that. It changes no other naming setting.

If you turn Renamer off or uninstall it, Cove changes nothing back on its own. You can then have Cove
turn on again the settings it turned off, or leave them off. If you turn them on in Whisparr
yourself, Cove leaves them on.

## What Whisparr shows you now

Whisparr's own file list shows every file you own at a path inside one of these folders, not at the
path Cove shows you. Two things follow, and both are worth knowing before you go looking.

**Deleting a file from disk from inside Whisparr does not delete your file.** It removes the second
name, so your own copy stays where it is and Cove still holds it. The next run gives that scene its
second name back.

**The names in there are not your names.** Each one is made from the file's own identity, so it
looks like `38-200000007e4de.mp4`. That is deliberate: a file's identity does not change when you
rename it, so renaming your own file never makes a second copy appear in Whisparr.

## What appears in your library paths

At the top of each library path that holds files being linked, Cove creates one folder named
`.wsync`. Inside it is one folder per entry Whisparr has, named for the identifier Whisparr knows
that entry by, and inside each of those is one second name per file you own for it.

Those second names cost no disk. A second name for a file is not a second copy: the same bytes
answer to both names, and the space comes back when the last name goes.

Cove's own library scan never looks inside it. The folder carries a `.coveignore` file whose one
line is `*`, which is how Cove is told to skip everything below a folder, so the second names never
turn up in your library as duplicates.

**The scene's folder in Whisparr changes too.** When Whisparr already had a scene with another
folder, the run sets the scene's folder in Whisparr to the one in `.wsync`. A library sync counts
these scenes as _moved to another folder_. None of your files move.

**Whisparr puts files in there too.** When Whisparr downloads a better file for a scene that already
has one, the new file goes in that scene's folder inside `.wsync`, and Cove gives it a name in your
library. The first download for a scene that has no file goes in the folder that Whisparr's own
folder format names, under its root folder. That is usually a folder in your library that you can
see.

## When you rename, move or delete a file

- **You rename it, or move it inside the same drive.** Nothing to do. The second name is a name for
  the same file, so it follows the file wherever it goes on that drive.
- **You move it to another drive.** A second name cannot cross a drive. The next run builds the
  second name on the new drive and moves Whisparr's entry to the folder there. The name on the old
  drive still holds the bytes. The next library sync takes it back, and then the space is free. A
  file that Whisparr downloaded into `.wsync` also has the name Whisparr gave it there. No run
  removes that name, so the old drive keeps the bytes until you delete the file in Whisparr.
- **You delete it.** The second name still holds the bytes. The next [library
  sync](./settings#library-sync) takes it back, and the space comes back with it. **Link my files**
  does not. A file that Whisparr downloaded into `.wsync` is the exception. No run removes the name
  Whisparr gave it there, so the space comes back when you delete the file in Whisparr.
- **You delete it and add another file for the same scene.** The next **Link my files** run gives
  Whisparr the new file.

## What a run tells you

A finished run states two main figures. A run that did nothing says why instead.

- **files linked** is how many of your files have their second name in place, from this run or an
  earlier one.
- **imported by Whisparr** is how many files Whisparr now has against an entry of its own. A run
  counts a file Whisparr already had and does not import it again.

**imported by Whisparr** is always there. Every other figure is left out when it is zero:

| Figure                        | What it counts                                                                                                     |
| ----------------------------- | ------------------------------------------------------------------------------------------------------------------ |
| folders created               | Folders Cove made in `.wsync`, one for each scene.                                                                 |
| folders refused               | Scenes whose folder or files Whisparr refused, or gave no answer about.                                            |
| not imported                  | Files Whisparr did not take.                                                                                       |
| links removed                 | Second names a library sync took back, because you deleted the file or moved it to another drive.                  |
| waiting for a later job       | Second names of deleted files that changed in the last hour. A later library sync takes them back.                 |
| performers listed in Whisparr | Performers Cove made visible in Whisparr. See [Performers in the linked scenes](#performers-in-the-linked-scenes). |

The two main figures can differ, because Whisparr can still be reading its catalog when Cove has
linked every file.

Whisparr makes an entry for each scene of a studio or performer as it reads that one's catalog.
Adding a studio or performer starts that read, and on one with a thousand scenes it takes several
minutes. **Link my files** waits for the read to finish before it hands anything over, and while it
waits its progress says _Waiting for Whisparr to finish reading this studio's scene list._ or
_Waiting for Whisparr to finish reading this performer's scene list._ A library run does not wait,
so the first library run after you add a studio usually imports fewer than it linked.

A run also names each kind of file it left out, such as files on a second drive or files whose
video has no ID.
[A job says some files were not linked](./troubleshooting#a-job-says-some-files-were-not-linked)
says what each line means and what to do.

## Performers in the linked scenes

**Link my files**, **Add my scenes** and the runs that start when you add a studio or performer or
turn monitoring on end with one more step. Cove lists in Whisparr the performers credited on the
studio's or performer's scenes. Whisparr shows each one on its **Performers** page, reads its photo
and details, and does not monitor it. [Performers shown in
Whisparr](./settings#performers-shown-in-whisparr) sets which ones:

| Choice                                                         | Performers Cove lists                                                                              |
| -------------------------------------------------------------- | -------------------------------------------------------------------------------------------------- |
| Performers in scenes you have                                  | The ones credited on a scene that you have in Cove. This is the default.                           |
| Every performer in the scenes of linked studios and performers | The ones credited on any scene Whisparr has for the studio or performer, also one you do not have. |
| Only performers you add yourself                               | None.                                                                                              |

A library sync, **Link my file** on one scene, and the job after a Cove scan list no performers. To
list them, run **Link my files** on the studio or the performer.

When Whisparr imports a file and reports it to Cove, Cove lists that scene's performers in the same
way within about a minute, so you do not need a new run for each release. If you hide a performer that
Cove listed, it stays hidden.

When Cove could not read the scene list, or Whisparr did not take the change, the run says _Cove
could not list every performer in Whisparr. The next Link my files run tries again._

## Starting the run that finishes the job

On the settings tab, under **Library sync**, count again once the catalogs have loaded.
Under **Already in Whisparr**, the page says how many entries have no file recorded. While there are
any, the **Sync library to Whisparr** button stays available, even when there is nothing left to
add. Select it, and the sync hands those files over.

Whisparr's catalog read takes as long as it takes, so a second run may still find some
outstanding. Count again later and run again.

## Link new files after each Cove scan

A file you add to Cove later is not linked until a run reaches it. Until then, Whisparr shows that
scene as missing, and a monitored missing scene downloads again.

To link new files as Cove finds them:

1. Open the **Whisparr Sync** settings tab.
2. Under **Settings**, turn on **Link new files after each Cove scan**.
3. Select **Save changes** in the bar at the foot of the page.

After each Cove library scan that added files, Cove now starts a background job named
**[Whisparr Sync] Link the files a Cove scan added**. It links each new file the way **Link my
file** links one scene. Its progress is in **Settings → Operations → Jobs**.

- The job links only files Cove adds after you save the setting. Sync the library once for the files
  you already had.
- The job links a file only if Cove has identified its scene and Whisparr already has that scene.
  A scan adds a file before you identify it, so the job often skips it and says _Some files were
  not linked. Their videos have no ID from the metadata source Whisparr uses._
- When you identify that scene in Cove later, the same job starts again and links the file. If you
  correct an ID the scene already had, the job can miss the change. Select **Link my file** on the
  scene's **Whisparr** tab instead.
- The job adds no scene to Whisparr and downloads nothing.
- One job takes at most 1,000 new files, and at most 1,000 scenes you identified later. If more are
  left, the job says _Cove added more files than one job takes. The job after each later scan takes
  the next ones._
- If Whisparr's answer about a scene or its files cannot be read, the job stops and says _Whisparr's
  answer about some scenes could not be read, so the job stopped. The job after the next scan tries
  their files again._ If the jobs after three Cove scans stop at the same scene, the third one skips
  that scene and goes on with the files after it. A job that starts because you identified a scene
  does not count toward the three. Cove's log then names the skipped scene. Select **Link my file**
  on its **Whisparr** tab to link it later.
- If Whisparr does not answer about a whole Cove library path, for example because it is on a slow
  drive, the third job skips every new file under that path and goes on with your other files. It
  says _Nothing under \<folder\> was linked: …_ Select **Link my file** on each scene, or run
  **Link my files** on its studio, to link the skipped files later.
- While a [setup check](./settings#setup-check) fails, the job sends nothing to Whisparr. It
  tries the same files again after the next scan.

A scene's **Whisparr** tab says when Whisparr does not have your file and offers **Link my file**,
which links that one scene. See
[When Whisparr does not have your file](./scenes#when-whisparr-does-not-have-your-file).

## Link new downloads while Renamer is on

Whisparr records a new download under the name the file has in your library. If Renamer changed that
name, Whisparr would lose the file and download it again. So while the Renamer extension is on, Cove
links each new download before Renamer renames it. There is nothing to turn on, and **Link new files
after each Cove scan** does not change it.

Soon after Whisparr reports a download, Cove starts a background job named **[Whisparr Sync] Link new
downloads**. It links only the downloaded file, not the scene's other files. When Whisparr has taken
the file, Renamer renames it, if its **Auto-rename on update** is on. Cove then makes the previews.

- If Whisparr stops answering while the job runs, Cove tries the rest again later, up to three times.
- If Whisparr did not take the file, the download is not renamed automatically. Select **Link my
  files** on the scene's studio or on one of its performers before you rename it yourself.
- While a [setup check](./settings#setup-check) fails, Cove starts no job. It makes the previews, and
  links the downloads after the check passes again. If Cove restarts before that, link them with
  **Link my files**.
- If you cancel the job before it starts, Cove starts it again. If you cancel it while it runs, its
  downloads are not renamed automatically.
- A download that Whisparr puts in `.wsync` needs no link, so Renamer can rename it at once.
