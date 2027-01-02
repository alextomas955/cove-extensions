---
id: link-your-files
title: Link the files you have
sidebar_position: 4
description: Tell Whisparr which scenes you already have, so it does not download them again.
---

Tell Whisparr which scenes you already have, so that it does not download them again. This is called
linking. Whisparr then uses your own file. Your files stay where they are and keep their names. Linking
downloads nothing and takes no extra disk space.

A [library sync](../settings#library-sync) links your whole library. Use this page for files you added
later, or when Whisparr does not have one of your files. Nothing is linked while a [setup
check](../settings#setup-check) fails.

:::warning[Whisparr can delete a linked file]

Whisparr deletes your file when it replaces it with a better one, and when you delete the scene with its files
in Whisparr. To get such a file back, set **Recycling Bin** in Whisparr's **Settings → Media Management** first.

:::

## Link the files of a studio or performer

1. Open the studio's or performer's page in Cove.
2. At the top right, select the round Whisparr icon, directly left of **Edit**.
3. In the menu, select **Sync my scenes**. It adds your scenes that Whisparr does not have, then links your
   files. It monitors and downloads nothing.

   ![On a studio page, the round icon left of Edit opens the Whisparr menu. Sync my scenes adds two scenes and links three files.](../img/link-studio-files.webp)

4. Wait for the result under the icon, such as _8 scenes added, 12 files linked._ Until then, the line says what
   the job does and how many scenes are done. It can wait several minutes for Whisparr to read the scene list.
   You can leave the page. The result is then in **Settings → Operations → Jobs**.

If some files were not linked, see [A job says some files were not
linked](../troubleshooting#a-job-says-some-files-were-not-linked). The figures are in [What the figures in a
result mean](../settings#what-the-figures-in-a-result-mean).

The menu has this row only when Whisparr has the studio or performer. If it does not, [add it on
the **Missing** tab](./get-missing-scenes#open-the-missing-tab), which links your files too.

## Link the files of a selection

1. Open the **Studios**, **Performers** or **Videos** page.
2. Move the pointer over a card and select the checkbox in its top left corner. Do the same for the
   other cards, 1,000 at most.
3. In the bar above the cards, select **Whisparr**, near the right end. [Control several
   scenes](./control-scenes#control-several-scenes) has a picture of these steps.
4. Select **Sync my scenes**. It starts at once, without a confirmation.

A line above the cards says what the job does and how many scenes are done, and then the result. A studio or performer that
Whisparr does not have is skipped.

## Link the file of one scene

When a video's **Whisparr** tab says **Whisparr does not have your file**, Whisparr can download the
scene again. Link the file to stop that.

1. Open the video in Cove.
2. In the column of icons at the left, select the puzzle piece, **Whisparr**. Move the pointer over an icon to
   read its name. In a narrow window, the tabs are in a row under the player.
3. In the box, select **Link my file**.

   ![A video is opened, its Whisparr tab is selected in the icon column at the left, then Link my file.](../img/link-my-file.webp)

The box goes away and the tab shows **File quality**. If the box is still there after two minutes, open
the tab again later. If the result says that the file was not linked, see [A job says some files were not
linked](../troubleshooting#a-job-says-some-files-were-not-linked).

## Sync new videos automatically

1. Open **Settings → Extensions → Whisparr Sync**. **Settings** is the gear icon at the top right of
   Cove.
2. On the **Settings** card, find **When a new video gets its ID**. Select **Tell Whisparr, and add the scene**. If Whisparr
   should have only the scenes that you add yourself, select **Tell Whisparr, but do not add the scene** instead.
3. Select **Save changes**.

The job **Sync new videos to Whisparr** then starts when a new video gets its ID, and after each scan that
added files. It downloads nothing. One job takes at most 1,000 new files. The job after the next scan takes the
rest.

For the videos that Cove already had, run a [library sync](../settings#library-sync) once.

## Change the ID of a video

Change the ID in any way you like: [type it](../troubleshooting#add-an-id), let Cove's metadata search
replace it, or take the scene that Cove found [in its Research
view](./control-scenes#when-cove-finds-a-better-scene).

If Whisparr had the file for the scene with the old ID, a job then corrects Whisparr:

- **The new scene gets your file**, if Whisparr has that scene. If it does not, run a [library
  sync](../settings#library-sync), which adds the scene and links the file. For a new video, [the
  setting](#sync-new-videos-automatically) can do this too.
- **The old scene is unmonitored and has the file no longer.** Without this, Whisparr could download the
  same wrong release again. The scene is not excluded, and nothing is deleted in Whisparr.

Your file stays where it is. The job is **Update files in Whisparr**, under **Settings → Operations → Jobs**. If
the new scene has no file after it, see [A file did not go to its new
scene](../troubleshooting#a-file-did-not-go-to-its-new-scene).

You can also do this:

- **Change the ID again.** The file goes to the scene with the newest ID. If you go back to the first ID, the
  first scene gets the file back but stays unmonitored. Monitor it again yourself.
- **Get the old scene as well.** Monitor it in Whisparr, or on the **Missing** tab of its studio. The download
  becomes a video of its own in Cove.
- **Keep the old scene out.** If you select **Monitor all scenes** for its studio or performer, the old scene is
  monitored again. To prevent that, exclude the scene.

## Move or rename a file

Move and rename your files as you like, in Cove, with Renamer or outside Cove. Whisparr then uses the file at its new
place. Cove tells Whisparr at once, or after the next Cove scan if you did it outside Cove.

Whisparr can use a file only in a folder below one of its root folders. If you move a file to another place, such
as a drive that Whisparr does not see, Cove unmonitors the scene. Whisparr would download it again otherwise. To
use a second drive:

1. Give Whisparr the drive. In Docker, mount it in Whisparr's container.
2. In Whisparr, go to **Settings → Media Management** and add a root folder on it.
3. In Cove, make sure that the folder is in a library path.
4. Run a [library sync](../settings#library-sync), then monitor the scene again if you want better files of it.

### Move or rename the file of a movie

Cove also tells Whisparr the new place of a [feature movie](../index.mdx#feature-movies-and-jav) that it imported from
Whisparr. Whisparr takes every video in the folder of a movie for that movie, and deletes the whole folder when you
delete the movie with its files. So keep other videos out of this folder. Cove looks only at the name of the folder:

- **The new folder has the name of the folder that Whisparr made for the movie**, such as _The Paper Kite (2021)_.
  Whisparr uses the file there. The folder can be in another place or on another drive.
- **The new folder has another name**, such as a folder for the studio. Cove unmonitors the movie, and Whisparr does
  not get the file. To give it back, move the file to a folder with the first name, then monitor the movie again in
  Whisparr. This works only while the video has one file in Cove.
- **Another file in the new folder has the old file name of the movie.** Cove unmonitors the movie here too, because
  Whisparr would use the wrong file.

## Convert a video you linked

You can convert a linked video to another format or a smaller size.

1. Convert the video. Keep its folder, name and file extension if you can.
2. In Cove, go to **Settings → Operations → Scan & Generate**. In the **Scan** box, select **Run**.

Whisparr uses the converted file from then on, and shows its quality after it reads the folder again. To have it do
that now, select **Refresh & Scan** on the scene's page in Whisparr. If the converted file has a lower quality and
you want no better one, unmonitor the scene.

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
9. Run a [library sync](../settings#library-sync). Whisparr then uses the converted file.

## What Whisparr can do with a linked file

Cove makes no copy and no second file. Whisparr has the path of your own file, so what you do to the file in
Whisparr happens to your file:

- **Whisparr replaces the file with a better one.** Whisparr puts the new file in the same folder and deletes the
  old one. The video in Cove keeps its details and gets the new file. Whisparr does this only for a scene that is
  monitored, or when you search for it. To keep the file you have, unmonitor the scene.
- **You delete the scene in Whisparr and select to delete its files.** Your file is deleted. Without that choice it
  stays.

Set **Recycling Bin** in Whisparr's **Settings → Media Management** to keep deleted files for some days. Choose a
folder that [Cove does not scan](./folders-and-names#keep-the-download-folder-out-of-coves-scan).

Your other videos in the same folder stay. The setup check **Scene folders** makes sure of that. With a folder for
each scene, Whisparr deletes the whole folder.

## Good to know

- **Files cannot be directly in a Whisparr root folder.** They must be in a folder below it. The folders can be of
  any kind, and one folder for all your files is enough. If your files are directly in the root folder, make a
  folder there, move them into it, then scan the library in Cove.
- **Whisparr has one file for each scene.** If you have a scene in several files, Whisparr gets the newest and
  keeps it when you add another. When you delete that file, Whisparr gets one of the others.
- **When you delete a file in Cove, Cove tells Whisparr.** It [unmonitors the
  scene](../settings#when-you-delete-a-file-in-cove), so Whisparr does not download it again. In the settings you
  can choose to exclude the scene, or to leave it monitored.
- **You need permission to use Whisparr Sync.** See [who can use
  it](../settings#who-can-open-and-change-these-settings). Without it these actions do not appear.
