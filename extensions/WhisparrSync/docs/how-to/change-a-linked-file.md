---
id: change-a-linked-file
title: Change, move or convert a linked file
sidebar_position: 5
description: Move, rename or convert a file that Whisparr uses, or give its video another ID, without a second download.
---

Move, rename or convert a file that Whisparr uses, or give its video another ID. Cove tells Whisparr, so that it does
not download the scene again.

## Move or rename a file

Move and rename your files as you like, in Cove, with Renamer or outside Cove. Cove gives Whisparr the new place at
once, or after the next Cove scan if you did it outside Cove. For a feature movie, [the name of the folder
matters](./feature-movies#move-or-rename-the-file-of-a-movie).

Whisparr can use a file only in a folder below one of its root folders. If you move a file to another place, such as a
drive that Whisparr does not see, Cove unmonitors the scene so that Whisparr does not download it again. To use a second
drive:

1. Give Whisparr the drive. In Docker, mount it in Whisparr's container.
2. In Whisparr, go to **Settings → Media Management** and add a root folder on it.
3. In Cove, make sure that the folder is in a library path.
4. Run a [library sync](../settings#library-sync), then monitor the scene again if you want better files of it.

## Change the ID of a video

Change the ID in any way you like: [type it](../troubleshooting#add-an-id), let Cove's metadata search
replace it, or take the scene that Cove found [in its Research
view](./control-scenes#when-cove-finds-a-better-scene).

If Whisparr had the file for the scene with the old ID, the job **Update files in Whisparr** then corrects Whisparr:

- **The new scene gets your file**, if Whisparr has that scene. If it does not, run a [library
  sync](../settings#library-sync), which adds the scene and links the file. For a new video, [the
  setting](./link-your-files#sync-new-videos-automatically) can do this too.
- **The old scene is unmonitored and no longer has the file.** Otherwise, Whisparr could download the same wrong
  release again. The scene is not excluded, and nothing is deleted in Whisparr.

Your file stays where it is. If the new scene has no file after the job, see [A file did not go to its new
scene](../troubleshooting#a-file-did-not-go-to-its-new-scene).

You can also do this:

- **Change the ID again.** The file goes to the scene with the newest ID. If you go back to the first ID, the
  first scene gets the file back but stays unmonitored. Monitor it again yourself.
- **Get the old scene as well.** Monitor it in Whisparr, or on the **Missing** tab of its studio. The download
  becomes a video of its own in Cove.
- **Keep the old scene out.** Exclude it. Otherwise, **Monitor all scenes** for its studio or performer monitors it
  again.

## Convert a video you linked

You can convert a linked video to another format or a smaller size.

1. Convert the video. Keep its folder, name and file extension if you can.
2. In Cove, go to **Settings → Operations → Scan & Generate**. In the **Scan** box, select **Run**.

Whisparr uses the converted file from then on, and shows its quality after it reads the folder again. To have it do
that now, select **Refresh & Scan** on the scene's page in Whisparr. If the converted file has a lower quality and
you want no better one, unmonitor the scene.

### If the file extension changes

Cove adds the converted file as a new video when its extension changes, such as from `.avi` to `.mp4`. The tags,
rating and history stay on the old video. Do not run **Clean** before you merge the two videos, because Clean deletes
a video that has no file left, with its tags, rating and history.

1. Convert the video, and keep the old file for now.
2. Run a Cove scan, as in step 2 above.
3. Open the old video. In its **Operations** menu (the three dots), select **Merge…**.
4. In **Merge others into this**, search for the converted video and select it. Then select **Compare
   metadata**.
5. Under **Files**, select **Make this the primary file** for the converted file. Without this, the video does
   not play after the old file is gone.
6. Select **Merge & attach 1 copy**. The old video keeps its details and its ID, and now has both files.
7. Delete the old file from the disk.
8. Go to **Settings → Operations → Maintenance** and select **Run** beside **Clean**. Clean now removes only
   Cove's record of the old file.
9. Run a [library sync](../settings#library-sync). Whisparr then uses the converted file.
