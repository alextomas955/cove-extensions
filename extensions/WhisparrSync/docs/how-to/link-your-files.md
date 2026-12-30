---
id: link-your-files
title: Link the files you have
sidebar_position: 4
description: Tell Whisparr which scenes you already have, so it does not download them again.
---

Tell Whisparr which scenes you already have, so that it does not download them again. This is called
linking. Your files stay where they are and keep their names. Linking downloads nothing and takes no
extra disk space.

A [library sync](../settings#library-sync) links your whole library. Use this page for files you added
later, or when Whisparr does not have one of your files. Nothing is linked while a [setup
check](../settings#setup-check) fails.

## Link the files of a studio or performer

1. Open the studio's or performer's page in Cove.
2. At the top right, select the round Whisparr icon, directly left of **Edit**.
3. In the menu, select **Add my scenes**. It links your files, and adds the scenes that Whisparr does
   not have. It monitors and downloads nothing.

   ![On a studio page, the round icon left of Edit opens the Whisparr menu. Add my scenes adds two scenes and links three files.](../img/link-studio-files.webp)

4. Read the result under the icon. It worked when **files linked** and **imported by Whisparr** are the
   same number, and no sentence after the figures says that something was not linked.

_Nothing was added_ is normal when Whisparr already has the scenes. Cove still links your files.

_Imported by Whisparr_ means that Whisparr accepted your file. It is not a download. If that number is
lower, see [A job says some files were not
linked](../troubleshooting#a-job-says-some-files-were-not-linked). The other figures are in [What the
figures in a result mean](../settings#what-the-figures-in-a-result-mean).

To link files without adding scenes, select **Link my files** instead.

The menu has these two rows only when Whisparr has the studio or performer. If it does not, [add it on
the **Missing** tab](./get-missing-scenes#open-the-missing-tab), which links your files too.

## Link the file of one scene

When a video's **Whisparr** tab says **Whisparr does not have your file**, Whisparr can download the
scene again. Link the file to stop that.

1. Open the video in Cove.
2. In the column of icons at the left, select the puzzle piece, **Whisparr**. Move the pointer over an icon to
   read its name. In a narrow window, the tabs are in a row under the player.
3. In the box, select **Link my file**.

   ![A video is opened, its Whisparr tab is selected in the icon column at the left, then Link my file.](../img/link-my-file.webp)

The box goes away and the tab shows **File quality**. If the box is still there after two minutes, open
the tab again later. If the result says that the file was not linked or not imported, see [A job says
some files were not linked](../troubleshooting#a-job-says-some-files-were-not-linked).

## Link new files after each Cove scan

1. Open **Settings → Extensions → Whisparr Sync**. **Settings** is the gear icon at the top right of
   Cove.
2. On the **Settings** card, turn on **Link new files after each Cove scan**.
3. Select **Save changes**.

After each scan that added files, a job links the ones whose scene Cove has identified and Whisparr
already has. One job takes at most 1,000 new files. The job after the next scan takes the rest.

## Change the ID of a video

Change the ID in any way you like: [type it](../troubleshooting#add-an-id), let Cove's metadata search
replace it, or take the scene that Cove found [in its Research
view](./control-scenes#when-cove-finds-a-better-scene).

If Whisparr had the file for the scene with the old ID, a job then corrects Whisparr:

- **The new scene gets your file**, if Whisparr has that scene. If it does not, run a [library
  sync](../settings#library-sync), which adds the scene and links the file.
- **The old scene is unmonitored and has the file no longer.** Without this, Whisparr could download the
  same wrong release again. The scene is not excluded, and nothing is deleted in Whisparr.

Your own file stays where it is. Only the hard link of the old scene goes. The job is **Move files to their
new scenes**, under **Settings → Operations → Jobs**. If the new scene has no file after it, see [A file did not go
to its new scene](../troubleshooting#a-file-did-not-go-to-its-new-scene).

You can also do this:

- **Change the ID again.** The file goes to the scene with the newest ID. If you go back to the first ID, the
  first scene gets the file back but stays unmonitored. Monitor it again yourself.
- **Get the old scene as well.** Monitor it in Whisparr, or on the **Missing** tab of its studio. The download
  becomes a video of its own in Cove.
- **Keep the old scene out.** If you select **Monitor all scenes** for its studio or performer, the old scene is
  monitored again. To prevent that, exclude the scene.

## Convert a video you linked

You can convert a linked video to another format or a smaller size. The converted file is a new file, so
it needs a new hard link.

1. In your conversion tool, exclude the folder `.wsync` in each library path. The hard links are there,
   and a tool that converts them makes second copies of your videos.
2. Convert the video. Keep its folder, name and file extension if you can.
3. In Cove, go to **Settings → Operations → Scan & Generate**. In the **Scan** box, select **Run**.
4. Run a [library sync](../settings#library-sync). It links the converted file and gives it to Whisparr. It
   removes the old hard link once Whisparr has recorded the converted file.

If the result says **waiting for a later job**, Whisparr did not record the converted file before the sync
ended, or the old file is less than an hour old. Run the sync again after an hour. If it says the same again,
see [Whisparr shows the old file of a video you
converted](../troubleshooting#whisparr-shows-the-old-file-of-a-video-you-converted).

### If the file extension changes

Cove adds the converted file as a new video when its extension changes, such as from `.avi` to `.mp4`. The
tags, rating and history stay on the old video. Do not run **Clean** before you merge the two videos. Clean
deletes a video that has no file left, with its tags, rating and history.

1. Convert the video, and keep the old file for now.
2. Run a Cove scan, as in step 3 above.
3. Open the old video. In its **Operations** menu (the three dots), select **Merge…**.
4. In **Merge others into this**, search for the converted video and select it. Then select **Compare
   metadata**.
5. Under **Files**, select **Make this the primary file** for the converted file. Without this, the video does
   not play after the old file is gone.
6. Select **Merge & attach 1 copy**. The old video keeps its details and its ID, and now has both files.
7. Delete the old file from the disk.
8. Go to **Settings → Operations → Maintenance** and select **Run** beside **Clean**. Clean now removes only
   Cove's record of the old file.
9. Run a [library sync](../settings#library-sync). If you run it before Clean, the result says that some files
   were not linked.

## What changes on disk

Cove makes a hard link for each file. A hard link puts the same file in a second folder and uses no
extra space. The hard links are in one folder, `.wsync`, at the top of each library path (a folder that
Cove scans):

```text
/data/
├── Northlight Pictures/
│   └── Harbour Lights.mp4
└── .wsync/
    └── <scene ID>/
        └── 38-200000007e4de.mp4
```

Do not delete `.wsync` while you use Whisparr with this library, because Whisparr reads your files
through it. When you delete a linked file in Whisparr, only the hard link goes. Your own file stays.

## Good to know

- **You can rename a file, or move it on the same drive.** The hard link follows it.
- **A file you move to another drive, or replace, needs a new link.** Select **Link my files** again, or
  run a library sync.
- **Cove links some new downloads by itself.** Without Renamer, it links a download that lands in the same
  folder as a linked file of another video. With Renamer, it links every download. When Whisparr later
  replaces a linked download with a better one, [the old file
  stays](../troubleshooting#the-old-file-stays-after-an-upgrade) in your library folder.
- **When you delete a file in Cove, its hard link goes too.** Cove first [unmonitors the scene in
  Whisparr](../settings#when-you-delete-a-file-in-cove), so Whisparr does not download it again. It does
  this also for a file that Whisparr downloaded and that has no link. In the settings you can choose to
  exclude the scene, or to leave it monitored.
- **Some deleted files keep their disk space for a while.** See [A deleted file still takes
  space](../troubleshooting#a-deleted-file-still-takes-space).
- **You need permission to use Whisparr Sync.** See [who can use it](../settings#who-can-open-and-change-these-settings). Without it these actions do
  not appear.
