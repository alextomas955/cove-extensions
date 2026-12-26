---
id: library-status
title: Show Whisparr status on library cards
sidebar_position: 5
---

Whisparr Sync adds a button to the toolbar of Cove's videos, studios and performers lists. Select it
and every card on the page gains a small badge saying what Whisparr has for that scene, studio or
performer.

Connect an instance first. See the [Settings reference](./settings).

## Where the button is

At the end of the toolbar above the list. It carries Whisparr's mark rather than a word, so its name
is on hover: **Show Whisparr status**, and **Hide
Whisparr status** once the badges are on.

The scene lists inside studio, performer, tag, gallery and group pages also have the button, but only
in a Cove version that has a place for it there. Without it, use the button on the Videos page. It
turns the badges on for those lists too.

**Your browser remembers the button.** The badges start off. Once you turn them on, they stay on
across list pages and page loads in this browser until you turn them off. While they are on, the
video cards on Cove's home page show them too. The home page has no button, so turn them off on a
list page.

## What each badge says

One badge per card, drawn in the small box Cove keeps below the card body. It never covers the
artwork.

| Badge        | What it means                                                                                 |
| ------------ | --------------------------------------------------------------------------------------------- |
| Monitored    | Whisparr has it and is monitoring it.                                                         |
| Unmonitored  | Whisparr has it and is not monitoring it.                                                     |
| Not added    | Whisparr does not have it.                                                                    |
| Excluded     | The scene is on Whisparr's exclusion list. Scene cards only.                                  |
| Unknown      | Whisparr was asked, and its answer did not say whether it has the entity.                     |
| No usable ID | Cove has no ID Whisparr can find the entity by. See [below](#when-a-card-shows-no-usable-id). |
| Working      | A job you started in this browser tab is still working through it.                            |

A scene card whose file Whisparr has also says **Downloaded** beside its state, with a drive mark. On
a videos page the count row ends with a **Downloaded** figure: how many of the cards it counts
Whisparr has the file for.

While Cove waits for an answer, each card on a list page keeps an empty line for its badge, and the
count row says "Checking Whisparr".

A card reads **Working** while a job you started from the selection bar in this tab covers it. When
the job ends, the badges and the count row are read again and show the new state. With the badges
off, nothing on the page changes.

These are the same words the Whisparr button and the Missing tab use. **Not added** and
**Unmonitored** are different answers: the first means Whisparr does not have the entity, the
second means it has it and does not monitor it.

A studio or performer added with **Add without monitoring** reads **Unmonitored**, because Whisparr
has its scenes and monitors none of them.

A studio or performer card never reads **Excluded**. Whisparr Sync reads Whisparr's exclusion list
for scenes only, so a badge on either of those cards would be claiming something Whisparr was never
asked. For the same reason, the count row on a studio or performer page has no
**Excluded** figure.

**A card shows the state alone. There is no count beside it**, such as how many of a studio's scenes
you hold. See [What this does not show](#what-this-does-not-show).

## The badges appear in the Grid display mode only

Cove mounts the in-card box this badge draws in only in its **Grid** display mode. In any other mode
the page offers, such as List, Wall or Tagger, there is nowhere on a card to put it.

The button is in the toolbar of every display mode, so you can select it where no badge can appear.
On a page that has cards, in a mode with no place for a badge, the row under the toolbar says
"Select Grid to see Whisparr status on the cards." Select **Grid** and the
badges are there, with nothing more to select. On a page with no cards, for example when a filter matches
nothing, the row stays empty.

A group can also hold images and galleries, and their cards show no badge in any mode. On a group page
that draws no video card, the row says "Whisparr status shows only on video cards in Grid."

## When a card shows No usable ID

Whisparr Sync asks Whisparr about an entity by the ID your library already stores for it, from the
metadata source Whisparr uses: StashDB or ThePornDB. A card with no such ID, or with two IDs naming
different entities, shows **No usable ID** instead of a status. Hover over it, or move the keyboard
focus to it, to see which source the ID must come from, such as _Cove has no usable StashDB ID for
this studio. Whisparr finds studios only by StashDB ID. Check the IDs under "Remote IDs" in the
studio's Edit dialog._ The count row above the cards counts these cards too, even when every card on
the page is **No usable ID**. Select its **No usable ID** figure to see where to check the IDs.

Nothing is sent for such a card, and no state is guessed: a badge reading **Not added** would claim
Whisparr does not have the entity, which is a different fact from Cove not knowing what to ask
about.

To fix the ID, add the missing one or remove the one that does not belong under **Remote IDs**. For
a studio or performer, select **Edit** on its page. For a scene, open the **Edit** tab of the video.

## When a card shows Unknown

**That one card's read settled nothing.** Whisparr was asked and the answer established neither
whether it has the entity nor whether it is monitoring it. The card reads **Unknown** rather than a
status Whisparr did not give, and the count row above the cards counts it under **Unknown**. To ask
again, select the button twice: once to hide the badges, once to show them.

## When no card shows a badge

**The whole page could not be read.** No card claims anything. The reason is stated once, above the
cards in place of the figures. The button's name on hover gives it too.

| The page says                                                                                                             | What happened                                                                                                        |
| ------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------- |
| Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.                                           | No connection is configured. The path is a link to the settings tab when your Cove account can open Cove's settings. |
| Cove could not reach Whisparr. Check that Whisparr is running.                                                            | Cove asked Whisparr and no answer came back, or Whisparr failed while it answered.                                   |
| Whisparr refused the API key. Copy the key from Whisparr's Settings → General into Settings → Extensions → Whisparr Sync. | Whisparr is running and does not accept the API key that Cove has.                                                   |
| Whisparr refused the request. The reason is in Whisparr's System → Log Files.                                             | Whisparr is running, but it refused the request for another reason, or Cove could not read its answer.               |
| Cove could not read the Whisparr status.                                                                                  | The request to Cove itself did not answer, so whether Whisparr was asked is not known.                               |
| Your Cove account cannot read Whisparr status. It needs the Videos view permission.                                       | Cove refused the read. See [Permissions](#permissions).                                                              |

When Cove could read only some of the cards, the count row shows their figures and the reason stands
under it. The other cards show no badge.

**Try again** reads the setup and the cards again. It is there when Cove could not reach Whisparr,
when Whisparr refused the request, and when Cove could not read the status. The other reasons stay
until you change the connection or the permission.

## What turning the badges on costs

Whisparr Sync asks Whisparr about each card separately, one request after another. A full page
of studio or performer cards is one request to your instance per card, and it takes noticeably longer
than a single card would.

**Turning the badges on asks about every card on the page, at any page size Cove offers**, including its largest.
Whisparr Sync carries at most 40 cards in one request to itself and sends as many of those as the
page needs, one after another, so no card is left without an answer and none is dropped.

- **Studio and performer cards:** one request per card.
- **Scene cards:** one request for the exclusion list covering each group of up to 40 cards, then one
  per card your library holds a scene identifier for.

Scroll far enough that Cove draws cards it had not drawn yet and those cards are asked about too, as
one further round of requests rather than one per card.

Nothing is cached between pages. Leaving the page and coming back asks again.

## What this does not show

**Selecting the button changes nothing.** It adds nothing to Whisparr, monitors nothing, downloads
nothing and writes nothing to your library. Whisparr Sync itself contacts no metadata source to
answer it: the identifier it asks about is the one your library already stores.

**The counts are for the page, never for your library.** The row under the toolbar says "On this page"
before its figures. On a page of more than 100 cards, and on an endless page, Cove draws only the
cards near the screen. The row then counts those cards and says "On screen". It leaves out a figure
that is zero. A tally that summed to the whole library would mean fetching every
matching entity from Cove and asking Whisparr about all of them every time, at a cost that grows
with your library.

**Only a scene card says whether Whisparr has the file.** Studio and performer cards and pages carry
no **Downloaded** mark or figure, because a file belongs to one scene.

## Permissions

Reading a card's status needs Cove's **Videos** view permission (`videos.read`). No part of this
surface needs permission to configure extensions, because no part of it writes anything. Without
the Videos view permission, the count row says _Your Cove account cannot read Whisparr status. It
needs the Videos view permission._ Ask an administrator to add it to your role.
