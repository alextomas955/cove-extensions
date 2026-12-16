---
id: linking
title: Link the files you already own
sidebar_position: 3
---

Whisparr holds one entry per folder, and your library is arranged the way you arrange it. So Cove
gives each file you own a second name in a folder it keeps for that scene or studio, and tells
Whisparr the entry lives there. Nothing is copied, nothing of yours is renamed, and none of your
files move.

This runs when you press **Reflect owned** on a studio or a performer, when you turn monitoring on,
and as part of a library run from the **Whisparr Sync** settings tab. It also runs after each Cove
library scan, if you turn that on. See
[Link new files after each Cove scan](#link-new-files-after-each-cove-scan).

**Reflect owned** and the run that starts when you turn monitoring on hand over only the scenes
Whisparr already holds. Cove finds each of the studio's or performer's scenes by its identifier in
the metadata source Whisparr uses, StashDB or ThePornDB, and never adds a scene to Whisparr. A
library run also registers the scenes Whisparr does not hold yet.

## Pass the setup check first

**Reflect owned**, turning monitoring on and a library run are unavailable while a check in the
[setup check](./settings.md#setup-check) fails. The checklist is at the top of the **Whisparr Sync**
settings tab. Three of its checks govern linking:

- **File renaming**: Whisparr's **Rename Movies** and **Rename Scenes** must be off. With renaming
  on, Whisparr moves what it takes in out of the folder Cove made for it.
- **Hard link**: Whisparr's **Use Hardlinks instead of Copy** must be on. With it off, Whisparr
  copies every file in full and your library uses twice the disk.
- **Library write**: Cove must be able to write in each library folder that matches a Whisparr root
  folder, and give a file a second name there.

A run checks the setup again when it starts. If a check fails then, the run sends nothing to
Whisparr, builds no folder and makes no second name.

## What Whisparr shows you now

Whisparr's own file list shows every file you own at a path inside one of these folders, not at the
path Cove shows you. Two things follow, and both are worth knowing before you go looking.

**Deleting a file from disk from inside Whisparr does not delete your file.** It removes the second
name, so your own copy stays where it is and Cove still holds it. The next run gives that scene its
second name back.

**The names in there are not your names.** Each one is made from the file's own identity, so it
looks like `38-200000007e4de.mp4`. That is deliberate: a file's identity does not change when you
rename it, so renaming your own file never makes a second copy appear in Whisparr.

## What appears in your library folders

At the top of each library folder that holds files being linked, Cove creates one folder named
`.wsync`. Inside it is one folder per
entry Whisparr holds, named for the identifier Whisparr knows that entry by, and inside each of
those is one second name per file you own for it.

Those second names cost no disk. A second name for a file is not a second copy: the same bytes
answer to both names, and the space comes back when the last name goes.

Cove's own library scan never looks inside it. The folder carries a `.coveignore` file whose one
line is `*`, which is how Cove is told to skip everything below a folder, so the second names never
turn up in your library as duplicates.

**Whisparr builds folders in there too.** Once an entry is registered inside `.wsync`, anything
Whisparr imports for that entry lands in a folder Whisparr composes for itself under the same place,
named its own way. So folders will appear in there that Cove did not make.

## When you rename, move or delete a file

- **You rename it, or move it inside the same drive.** Nothing to do. The second name is a name for
  the same file, so it follows the file wherever it goes on that drive.
- **You move it to another drive.** A second name cannot cross a drive. The next run builds the
  second name on the new drive, moves Whisparr's entry to the folder there, and takes the name on
  the old drive back, which frees the bytes it was still holding.
- **You delete it.** The next run takes the second name back, and the space comes back with it.

## A file Cove did not put there

A run's closing line sometimes says: _Some files in the folders Whisparr was given were not put
there by Cove, so they were left alone._

That is a file Whisparr downloaded into one of these folders and Cove could not place in your
library. It is still where Whisparr put it. Cove never removes it, however long it sits there, and
never removes anything else it did not write. Move it into your library yourself, and Cove's next
scan will pick it up. The **Whisparr Sync** settings tab reports these too, as _Cove couldn't
place this file in your library, so it stayed where Whisparr put it._ See
[Files that did not reach your library](./settings.md#files-that-did-not-reach-your-library).

## What a run tells you

A finished run states two figures, and they count different things:

- **linked** is how many second names Cove made.
- **recorded by Whisparr** is how many files Whisparr now holds against an entry of its own.

They differ on purpose. A run can make every second name and hand them all over, and Whisparr's own
queue can still be minutes behind after it re-reads its catalogue. The figures are about what Cove
sent; Whisparr's own screens are where you see what it has taken in.

Whisparr makes an entry for each scene of a studio or performer as it reads that one's catalogue.
Registering a studio or performer starts that read, and on a large one it runs for hours. **Reflect
owned** waits for the read to finish before it hands anything over, and while it waits its progress
says _Waiting for Whisparr to finish reading this studio's catalogue._ or _Waiting for Whisparr to
finish reading this performer's catalogue._ A library run does not wait, so the first library run
after you register a studio usually records less than it linked.

Files of a scene Whisparr holds no entry for are not handed over, and the run says: _Some files were
not handed to Whisparr: it holds no entry for the scenes they belong to._ That is usually a scene
the scope you chose leaves out, such as an older scene under **Monitor new releases**. Cove does not add
the scene, so your choice stands.

Files whose scene Cove cannot name to Whisparr are not handed over either. Where none of a studio's
or performer's files can be named, the run says: _Files whose scene carries no identifier in the
metadata source Whisparr uses were not handed to Whisparr._ Give the scene a StashDB or ThePornDB
identifier in Cove, whichever one your Whisparr uses, and run **Reflect owned** again.

Files Cove holds outside every one of its library paths are not handed over either. The run says:
_Nothing could be handed to Whisparr: Cove holds these folders under none of its library paths._
Where it handed other files over, the sentence starts _Some folders were not handed to Whisparr_
instead. Add the folder that holds those files as a library path in Cove, and run **Reflect owned**
again.

## Starting the run that finishes the job

On the settings tab, press **Refresh** in **Sync your library to Whisparr** once the catalogues have
loaded, and the **Of those, with no file recorded** row says how many entries Whisparr holds no file
for. While that row is above zero the **Sync library to Whisparr** button stays available, even when
there is nothing left to register, and its confirmation names the figure. Press it, and the run
hands those files over.

Whisparr's catalogue read takes as long as it takes, so a second run may still find some
outstanding. Count again later and run again.

## Link new files after each Cove scan

A file you add to Cove later is not linked until a run reaches it. Until then, Whisparr lists that
scene as missing, and a monitored missing scene downloads again.

To link new files as Cove finds them:

1. Open the **Whisparr Sync** settings tab.
2. In **Sync your library to Whisparr**, turn on **Link new files after each Cove scan**.
3. Select **Save changes** in the bar at the foot of the page.

After each Cove library scan that added files, Cove now starts a background job named **Link the
files a Cove scan added**. It links each new file the way **Link my file** links one scene. Follow
it with the **Jobs** button in Cove's top bar.

- The job links only files Cove adds after you save the setting. Sync the library once for the files
  you already had.
- The job links a file only if Cove has identified its scene and Whisparr already holds that scene.
  A scan adds a file before you identify it, so the job often skips it and says _Files whose scene
  carries no identifier in the metadata source Whisparr uses were not handed to Whisparr._
- When you identify that scene in Cove later, the same job starts again and links the file. If you
  correct an identifier the scene already had, the job can miss the change. Press **Link my file**
  on the scene's **Whisparr** tab instead.
- The job adds no scene to Whisparr and downloads nothing.
- One job takes at most 1,000 new files, and at most 1,000 scenes you identified later. If more are
  left, the job says _Cove added more files than one run takes. The run after each later scan takes
  the next ones._
- If Whisparr's answer about a scene cannot be read, the job stops and says _Whisparr's answer
  about some scenes could not be read, so the job stopped. The run after the next scan tries their
  files again._ If three jobs in a row stop at the same file, the third one skips that file and
  goes on with the files after it. Cove's log then names the skipped file. Press **Link my file**
  on its scene's **Whisparr** tab to link it later. For a scene you identified after its file was
  skipped, the job counts it as refused and goes on, and no later job tries it again. Press **Link
  my file** for it.
- While a [setup check](./settings.md#setup-check) fails, the job sends nothing to Whisparr. It
  tries the same files again after the next scan.

A scene's **Whisparr** tab warns about a file Whisparr does not have and offers **Link my file**,
which links that one scene. See
[Control one scene](./scenes.md#when-whisparr-has-no-file-for-a-scene-cove-has).

## Where it stops short

**A studio whose files sit on two drives is registered on one of them.** Whisparr holds one folder
per entry and a folder is on one drive. Cove registers the entry on the drive most of that studio's
files are on, leaves the files on the other drive where they are, and says so: _Some files were not
linked: they are not on the drive Cove keeps their entity's folder on, and nothing was copied._

**Cove has to be able to write inside your library folders.** Where it cannot, it builds no folder
and links nothing there, and the run says which library folder it was: _Nothing under \<folder\> was
given a folder of its own: Cove could not write inside that library path._

**On Linux, Cove also has to be able to write the file it is linking.** The kernel refuses a second
name for a file the linking user neither owns nor may write. Your own library files are Cove's to
write, so this does not touch them. A file Whisparr downloaded belongs to Whisparr's user, which is
the ordinary arrangement when Cove and Whisparr run in separate containers, and Cove can only give
it a second name if the two share a user or a group with write access to it. Sharing the folder is
not enough.
