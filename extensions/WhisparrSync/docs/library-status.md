---
id: library-status
title: Show Whisparr status on library cards
sidebar_position: 5
---

Whisparr Sync adds a button to the toolbar of Cove's videos, studios and performers lists. Press it
and every card on the page gains a small badge saying what your Whisparr holds for that scene,
studio or performer.

Connect an instance first. See the [Settings reference](./settings).

## Where the button is

In the toolbar above the list, in the group with Cove's own display-mode buttons. It carries
Whisparr's mark rather than a word, so its name is on hover: **Show Whisparr status**, and **Hide
Whisparr status** once the badges are on.

**Your browser remembers the button.** The badges start off. Once you turn them on, they stay on
across list pages and page loads in this browser until you turn them off.

## What each badge says

One badge per card, drawn in the small box Cove keeps below the card body. It never covers the
artwork.

| Badge         | What it means                                                      |
| ------------- | ------------------------------------------------------------------ |
| ● Monitored   | Whisparr holds it and is monitoring it.                            |
| ○ Unmonitored | Whisparr holds it and is not monitoring it.                        |
| – Not added   | Whisparr has no entry for it.                                      |
| ⊘ Excluded    | The scene is on your Whisparr's exclusion list. Scene cards only.  |
| Working       | A run you started in this browser tab is still working through it. |

A scene card whose file Whisparr has also carries a drive mark beside its state. Hover over the mark
to see its name: **Downloaded**, Whisparr's own word for it. On a videos page the count row adds a
**Downloaded** figure: how many of the cards on the page Whisparr has the file for.

A card reads **Working** while a run you started from the selection bar in this tab covers it. When
the run ends, the badges and the count row are read again and show the new state. With the badges
off, nothing on the page changes.

These are the same words the Whisparr button and the Missing tab use. **Not added** and
**Unmonitored** are different answers: the first means your Whisparr has never heard of the entity,
the second means it holds it and is leaving it alone.

A studio or performer added with **Add without monitoring** reads **Unmonitored**, because Whisparr lists its
scenes and wants none of them.

A studio or performer card never reads **Excluded**. Whisparr Sync reads your Whisparr's exclusion
list for scenes only, so a badge on either of those cards would be claiming something your instance
was never asked. For the same reason, the count row on a studio or performer page has no
**Excluded** figure.

**A card shows the state alone. There is no count beside it**, such as how many of a studio's scenes
you hold. See [What this does not show](#what-this-does-not-show).

## The badges appear in the Grid display mode only

Cove mounts the in-card box this badge draws in only in its **Grid** display mode. In any other mode
the page offers, such as List, Wall or Tagger, there is nowhere on a card to put it.

The button is in the toolbar of every display mode, so you can press it where no badge can appear.
On a page that has cards, in a mode with no place for a badge, the button says on hover: "This
display mode has no place for a per-card status. Switch to the Grid display mode to see it." Switch
to Grid and the badges are there, with no second press. On a page with no cards, for example when a
filter matches nothing, the button gives no reason.

## When a card shows Not linked

Whisparr Sync asks your Whisparr about an entity by the identifier your library already stores for
it, from the metadata source your Whisparr uses: StashDB or ThePornDB. A card with no such link, or
with two links naming different entities, shows **Not linked** instead of a status. Hover it to see
which source the link must come from. The count row above the cards counts these cards too, even
when every card on the page is **Not linked**, and its **Not linked** figure gives the same reason
on hover.

Nothing is sent for such a card, and no state is guessed: a badge reading **Not added** would claim
your Whisparr has no entry, which is a different fact from Cove not knowing what to ask about. Add
the missing link, or remove the one that does not belong, on the entity's page in Cove.

## When a card shows nothing at all

A card with no badge looks exactly as it does with the button off.

**That one card's read settled nothing.** Your Whisparr was asked and the answer established
neither whether it holds the entity nor whether it is monitoring it. The card stays blank rather
than reading as a status your instance gave, and the count row above the cards counts it under
**Unknown**. Press the button again to ask again.

**The whole page could not be read.** No card claims anything, and the reason is on the button
rather than on every card. Which reason the button gives says what happened:

| On the button                                                 | What happened                                                                          |
| ------------------------------------------------------------- | -------------------------------------------------------------------------------------- |
| No Whisparr is connected, so no card can show a status.       | No connection is configured. See the [Settings reference](./settings).                 |
| Couldn't reach Whisparr, so no card can show a status.        | Cove asked your instance and no answer came back.                                      |
| The status check didn't finish, so no card can show a status. | The request to Cove itself did not answer, so whether Whisparr was asked is not known. |

The button still works in every case, and pressing it again asks again. The count row above the
cards is hidden on such a page, because it would show zeroes for states no one read. With no
Whisparr connected, the row shows **No Whisparr instance is connected** instead, with a link to the
Whisparr Sync settings tab.

## What one press costs

Whisparr Sync asks your Whisparr about each card separately, one request after another. A full page
of studio or performer cards is one request to your instance per card, and it takes noticeably longer
than a single card would.

**One press asks about every card on the page, at any page size Cove offers**, including its largest.
Whisparr Sync carries at most 40 cards in one request to itself and sends as many of those as the
page needs, one after another, so no card is left without an answer and none is dropped.

- **Studio and performer cards:** one request per card.
- **Scene cards:** one request for the exclusion list covering each group of up to 40 cards, then one
  per card your library holds a scene identifier for.

Scroll far enough that Cove draws cards it had not drawn yet and those cards are asked about too, as
one further round of requests rather than one per card.

Nothing is cached between pages. Leaving the page and coming back asks again.

## What this does not show

**Pressing the button changes nothing.** It adds nothing to Whisparr, monitors nothing, downloads
nothing and writes nothing to your library. Whisparr Sync itself contacts no metadata source to
answer it: the identifier it asks about is the one your library already stores.

**The counts are for the page, never for your library.** The row under the toolbar counts the cards
on screen and says so on hover. A tally that summed to the whole library would mean fetching every
matching entity from Cove and asking Whisparr about all of them on every press, at a cost that grows
with your library.

**Only a scene card says whether Whisparr has the file.** Studio and performer cards and pages carry
no **Downloaded** mark or figure, because a file belongs to one scene.

## Permissions

Reading a card's status needs Cove's **Videos** view permission (`videos.read`). No part of this
surface needs permission to configure extensions, because no part of it writes anything.
