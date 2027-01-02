---
id: link-your-files
title: Link the files you have
sidebar_position: 4
description: Tell Whisparr which scenes you already have, so it does not download them again.
---

Link your files so that Whisparr knows which scenes you have and does not download them again. Whisparr uses your
files where they are. Linking does not move, rename or download anything, and takes no extra disk space.

A [library sync](../settings#library-sync) links your whole library. Use this page for files you added later, or when
Whisparr does not have one of your files. Nothing is linked while a [setup check](../settings#setup-check) fails.

:::warning[Whisparr can delete a linked file]

Whisparr uses your own file, not a copy. It deletes the file when it replaces it with a better one, and when you
delete the scene with its files in Whisparr. If each scene has its own folder, Whisparr then deletes the whole folder,
with any other video in it.

To keep the file you have, unmonitor the scene and do not search for it. To get deleted files back, set **Recycling
Bin** in Whisparr's **Settings → Media Management** first, to a folder that [Cove does not
scan](./folders-and-names#keep-the-download-folder-out-of-coves-scan).

:::

## Link the files of a studio or performer

1. Open the studio's or performer's page in Cove.
2. At the top right, select the round Whisparr icon, directly left of **Edit**.
3. In the menu, select **Sync my scenes**. It adds your scenes that Whisparr does not have, then links your
   files. It monitors and downloads nothing.

   ![On a studio page, the round icon left of Edit opens the Whisparr menu. Sync my scenes adds two scenes and links three files.](../img/link-studio-files.webp)

4. Wait for the result under the icon, such as _8 scenes added, 12 files linked._ This can take several minutes. If
   you leave the page, the result is in **Settings → Operations → Jobs**.

If some files were not linked, see [A job says some files were not
linked](../troubleshooting#a-job-says-some-files-were-not-linked). The other figures are in [What the figures in a
result mean](../settings#what-the-figures-in-a-result-mean).

**Sync my scenes** is in the menu only when Whisparr has the studio or performer. If it does not, [add it on the
**Missing** tab](./get-missing-scenes#open-the-missing-tab), which links your files too.

## Link the files of a selection

1. Open the **Studios**, **Performers** or **Videos** page.
2. Move the pointer over a card and select the checkbox in its top left corner. Do the same for the
   other cards, 1,000 at most.
3. In the bar above the cards, select **Whisparr**, near the right end. [Control several
   scenes](./control-scenes#control-several-scenes) has a picture of these steps.
4. Select **Sync my scenes**. It starts at once, without a confirmation.

A line above the cards shows the progress, and then the result. A studio or performer that Whisparr does not have is
skipped.

## Link the file of one scene

When a video's **Whisparr** tab says **Whisparr does not have your file**, Whisparr can download the
scene again. Link the file to stop that.

1. Open the video in Cove.
2. In the column of icons at the left, select the puzzle piece, **Whisparr**. In a narrow window, the tabs are in a
   row under the player.
3. In the box, select **Link my file**.

   ![A video is opened, its Whisparr tab is selected in the icon column at the left, then Link my file.](../img/link-my-file.webp)

The box goes away and the tab shows **File quality**. If the box is still there after two minutes, open
the tab again later. If the result says that the file was not linked, see [A job says some files were not
linked](../troubleshooting#a-job-says-some-files-were-not-linked).

## Sync new videos automatically

1. In Cove, open **Settings → Extensions → Whisparr Sync**.
2. On the **Settings** card, find **When a new video gets its ID**. Select **Tell Whisparr, and add the scene**. If
   Whisparr should have only the scenes that you add yourself, select **Tell Whisparr, but do not add the scene**
   instead.
3. Select **Save changes**.

The job **Sync new videos to Whisparr** then starts when a new video gets its ID, and after each scan that added files.
It downloads nothing. One job takes at most 1,000 new files, and the rest follow after the next scan.

For the videos that Cove already had, run a [library sync](../settings#library-sync) once.

## Good to know

- **Files cannot be directly in a Whisparr root folder.** They must be in a folder below it, and one folder for all
  your files is enough. If yours are directly in the root folder, move them into a folder there, then scan the library
  in Cove.
- **Whisparr has one file for each scene.** If you have a scene in several files, Whisparr gets the newest and
  keeps it when you add another. When you delete that file, Whisparr gets one of the others.
- **When you delete a file in Cove, Cove tells Whisparr.** It [unmonitors the
  scene](../settings#when-you-delete-a-file-in-cove), so Whisparr does not download it again. In the settings you can
  choose to leave the scene monitored, or to exclude it.
