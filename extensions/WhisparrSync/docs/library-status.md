---
id: library-status
title: Show Whisparr status on library cards
sidebar_position: 5
---

A button in the toolbar of Cove's videos, studios and performers lists puts a small badge on every
card. The badge says what Whisparr has for that scene, studio or performer.

Connect Whisparr first. See the [Quick start](./quick-start).

## Turn the badges on

1. Open the videos, studios or performers list.
2. At the end of the toolbar, select the button with Whisparr's mark, **Show Whisparr status**.
3. If the row under the toolbar says _Select Grid to see Whisparr status on the cards._, select the
   **Grid** display mode.

To turn the badges off, select the button again. It is now named **Hide Whisparr status**.

- The button only reads. It changes nothing in Whisparr or in your library.
- Your browser remembers the choice for every list. The video cards on Cove's home page follow it too.
- The video lists on studio, performer, tag, gallery and group pages have the button only when your
  Cove version has a place for it there. Without it, use the button on the Videos page.
- On a group page with no video cards, the row says _Whisparr status shows only on video cards in
  Grid._ Images and galleries have no badge.

## What each badge says

| Badge        | What it means                                                                         |
| ------------ | ------------------------------------------------------------------------------------- |
| Monitored    | Whisparr has it and is monitoring it.                                                 |
| Unmonitored  | Whisparr has it and is not monitoring it.                                             |
| Not added    | Whisparr does not have it.                                                            |
| Excluded     | The scene is on Whisparr's exclusion list. Scene cards only.                          |
| Unknown      | Whisparr answered, but did not say whether it has it.                                 |
| No usable ID | Cove has no ID Whisparr can find it by. See [below](#when-a-card-shows-no-usable-id). |
| Working      | A job you started from the selection bar in this browser tab is still working on it.  |

A scene card also says **Downloaded**, with a drive mark, when Whisparr has a file for the scene.
Studio and performer cards never do, because a file belongs to one scene.

The row under the toolbar counts the cards by badge, after **On this page**. On a page of more than
100 cards, and on an endless page, it counts only the cards near the screen, after **On screen**. A
figure that is zero is left out. While cards are still being read, the row says _Checking Whisparr_.

## When a card shows No usable ID

Whisparr finds a scene, studio or performer by its ID from the metadata source Whisparr uses, StashDB
or ThePornDB. The card has no such ID in Cove, or has more than one.

Hover over the badge to see which source the ID must come from. Then add the missing ID, or remove
the wrong ones, under **Remote IDs**:

- For a studio or performer, select **Edit** on its page.
- For a scene, open the **Edit** tab of the video.

## When a card shows Unknown

To ask again, select the toolbar button twice: once to hide the badges, once to show them.

## When no card shows a badge

The row under the toolbar gives the reason:

| The page says                                                                                                             | What to do                                                                               |
| ------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------- |
| Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.                                           | Connect Whisparr.                                                                        |
| Cove could not reach Whisparr. Check that Whisparr is running.                                                            | Start Whisparr, then select **Try again**.                                               |
| Whisparr refused the API key. Copy the key from Whisparr's Settings → General into Settings → Extensions → Whisparr Sync. | Copy the key again.                                                                      |
| Whisparr refused the request. The reason is in Whisparr's System → Log Files.                                             | Read the reason in Whisparr, then select **Try again**.                                  |
| Cove could not read the Whisparr status.                                                                                  | Select **Try again**.                                                                    |
| Your Cove account cannot read Whisparr status. It needs the Videos view permission.                                       | Ask an administrator to add the **Videos** view permission (`videos.read`) to your role. |

When Cove could read only some of the cards, the row shows their figures with the reason under it.
