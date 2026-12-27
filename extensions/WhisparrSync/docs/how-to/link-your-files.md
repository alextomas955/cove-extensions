---
id: link-your-files
title: Link the files you have
sidebar_position: 4
description: Tell Whisparr which scenes you already have, so it does not download them again.
---

Tell Whisparr which scenes you already have, so that it does not download them again. Linking moves,
copies, renames and downloads nothing.

To link your whole library, use [Library sync](../settings#library-sync). Nothing is linked while a [setup
check](../settings#setup-check) fails.

## Link the files of a studio or performer

1. Open the studio's or performer's page in Cove.
2. In the row of buttons beside **Edit**, select the button with Whisparr's mark.

   ![The Whisparr button's menu open on a studio page, with Add my scenes and Link my files in the list.](../img/whisparr-menu.jpg)

3. Select **Link my files**. It covers the scenes Whisparr already has. To also add the scenes it does
   not have, select **Add my scenes** instead. They are added unmonitored.

A line under the button shows the result. See [What the linking figures
mean](../settings#what-the-linking-figures-mean).

The two rows show only when Whisparr has the studio or performer. If it does not, [add it on the
**Missing** tab](./get-missing-scenes#open-the-missing-tab), which links your files too.

## Link the file of one scene

When the video's **Whisparr** tab says **Whisparr does not have your file**, Whisparr can download a
monitored scene again. Link the file to stop that.

1. Open the video in Cove and select its **Whisparr** tab.
2. In the box, select **Link my file**.

   ![The box Whisparr does not have your file, with the Link my file button.](../img/file-not-linked.jpg)

3. Wait for the box to go away. If it is still there after two minutes, open the tab again later.

If the result says that the file was not linked, see [A job says some files were not
linked](../troubleshooting#a-job-says-some-files-were-not-linked).

## Link new files after each Cove scan

1. Open **Settings → Extensions → Whisparr Sync**.
2. Under **Settings**, turn on **Link new files after each Cove scan**.
3. Select **Save changes**.

After each scan that added files, a job links the ones whose scene Cove has identified and Whisparr
already has. If you identify a scene later, the job links its file then. One job takes
at most 1,000 new files, and the job after the next scan takes the rest. If you correct an ID that was
already there, select **Link my file** on the video's **Whisparr** tab.

## What changes on disk

Cove gives each file a hard link: a second name for the same file, which takes no extra space. The hard
links are in one folder, `.wsync`, at the top of each library path:

```text
/data/
├── Northlight Pictures/
│   └── Harbour Lights.mp4
└── .wsync/
    └── <scene ID>/
        └── 38-200000007e4de.mp4
```

Cove's library scan skips `.wsync`. Do not delete it while you use Whisparr with this library, because
Whisparr reads your files through it. When you delete a linked file in Whisparr, only the hard link
goes. Your own file stays.

## Good to know

- **You can rename a file, or move it on the same drive.** The hard link follows it.
- **A file you move to another drive, or replace, needs a new link.** Select **Link my files** again.
- **A file you delete, or move to another drive, keeps its old space until the next library sync.** The
  sync removes the old hard link. **Link my files** does not.
- **Cove does not remove a file that Whisparr downloaded into `.wsync`.** To get the space back, delete
  the file in Whisparr too.
- **You need permission to configure extensions, `extensions.configure`.** Without it these actions do
  not appear.
