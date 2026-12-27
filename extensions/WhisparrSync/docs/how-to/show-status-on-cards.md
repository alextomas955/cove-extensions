---
id: show-status-on-cards
title: Show Whisparr status on cards
sidebar_position: 6
description: See on every video, studio and performer card what Whisparr has for it.
---

See on every video, studio and performer card what Whisparr has for it.

## Turn the badges on

1. Open the **Videos**, **Studios** or **Performers** page.
2. In the toolbar, select the round Whisparr icon, directly left of **+ New**. Its name is **Show
   Whisparr status**.

   ![On the Videos page, the round icon left of New is selected. It turns blue, and each card gets a badge.](../img/show-status.webp)

The icon turns blue. After a few seconds, each card has a badge at the bottom, and a row under the
toolbar counts them.

If you see no badges, select **Grid**, the icon with four squares in the toolbar. To turn the badges
off, select the round icon again.

## What each badge says

| Badge            | What it means                                                                                                                                                                                                                                                                                      |
| ---------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Monitored**    | Whisparr has it, and downloads its new or missing scenes by itself.                                                                                                                                                                                                                                |
| **Unmonitored**  | Whisparr downloads nothing for a video by itself. This is normal for a video you have. For a studio or performer, Whisparr downloads none of its new scenes, but a scene that is already monitored can still download. See [how to stop those](./monitor-studio-or-performer#turn-monitoring-off). |
| **Not added**    | Whisparr does not have it. To add your scenes, use a [library sync](../settings#library-sync) or [select the videos](./control-scenes#control-several-scenes).                                                                                                                                     |
| **Excluded**     | The scene is on Whisparr's exclusion list, the scenes that Whisparr must not add.                                                                                                                                                                                                                  |
| **Downloaded**   | Whisparr has a file for the scene. Shown beside another badge.                                                                                                                                                                                                                                     |
| **Unknown**      | Whisparr did not say whether it has it. To ask again, turn the badges off and on.                                                                                                                                                                                                                  |
| **No usable ID** | Cove has no ID, or more than one, from StashDB or ThePornDB, the source that Whisparr uses. See [how to correct it](../troubleshooting#a-studio-performer-or-video-has-no-id-or-the-wrong-one).                                                                                                    |
| **Working**      | A job you started from the selection bar in this browser tab is not finished.                                                                                                                                                                                                                      |

## Good to know

- **The badges change nothing.** They only read Whisparr.
- **Your browser remembers the choice.** It applies to all three pages.
- **On a page with many cards, the row counts only the cards near the screen.** It then says **On
  screen**.
- **If no card has a badge, that row says why.** See [Library cards show no
  status](../troubleshooting#library-cards-show-no-status).
- **You need the Videos view permission, `videos.read`.** Without it, that row says so.
