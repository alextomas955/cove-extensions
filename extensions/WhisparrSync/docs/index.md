---
id: index
title: Whisparr Sync
slug: /
---

Whisparr Sync connects Cove to the Whisparr v5 instance you run, so the two agree about what your
library holds.

To set it up, follow the [Quick start](./whisparr-sync/quick-start).

![The Missing tab of a studio, listing scenes Whisparr has and the library does not, each with its state and buttons to monitor it and search for it.](./img/missing-scenes.jpg)

Your own files stay where they are. When you link them, Cove gives each one a second name that
Whisparr uses, and that takes no extra disk space:

```text
Before                              After
/data/                              /data/
└── Northwind Films/                ├── Northwind Films/
    └── Harbour Lights.mp4          │   └── Harbour Lights.mp4
                                    └── .wsync/
                                        └── <scene ID>/
                                            └── 38-200000007e4de.mp4
```

## What you can do today

Installing this release adds a **Whisparr Sync** tab under Settings → Extensions. From it you can:

- **Check the setup.** The top of the tab says whether Whisparr is connected, and how to fix each
  check that fails. Every action that changes Whisparr stays unavailable while a check fails. See
  [Setup check](./whisparr-sync/settings#setup-check).
- **Choose the quality profile** that Cove gives to what it adds to Whisparr, and enter where
  Whisparr has a library path when Cove cannot find it. See [Quality
  profile](./whisparr-sync/settings#quality-profile) and [Library
  paths](./whisparr-sync/settings#library-paths).
- **Connect to Whisparr.** Enter its address and API key, then select **Connect**.
  Cove tests the pair before it stores it, and refuses an instance that is not Whisparr v5.
- **Let Whisparr tell Cove about downloads.** After **Connect**, Cove finds an address Whisparr can
  reach it at and writes Cove's webhook into Whisparr there. You can also copy
  the webhook URL and paste it into Whisparr yourself. The page says when the last
  import arrived through it.
- **Import the files Whisparr downloads.** A delivery through that webhook is matched against your Cove
  library paths and the file is brought into your library. The tab lists the newest files Cove did
  not import, under the reason and what to do about it. Most have a **Try again** button.
- **Sync library to Whisparr.** A sync adds the scenes you already have to Whisparr and links
  your files to them. Cove can also link new files after each of its library scans. See
  [Link the files you already own](./whisparr-sync/linking).

It also adds a Whisparr button to studio and performer pages, and one to those lists' selection bars:

- **Monitor a studio or a performer from its own page**, at either of two scopes.
  Monitoring itself asks Whisparr to search for nothing. The wider scope asks you to confirm first,
  because Whisparr then adds and wants the back catalog.
- **Add the scenes Cove has that Whisparr does not**, from that same menu, with **Add my scenes**.
  Nothing is downloaded, and a scene already in Whisparr is left alone.
- **Link the files you already own into place**, from that same menu, with **Link my files**. It also runs
  by itself when you turn monitoring on. Cove gives each file a second name in a folder it keeps
  for that entity inside your own library paths, so nothing is copied and none of your files move.
  Read [Link the files you already own](./whisparr-sync/linking) for what appears in those folders, what
  Whisparr's file list shows afterwards, and the setup it depends on.
- **Ask Whisparr to search for what it monitors**, from that same menu. This is the one action on
  this menu that downloads.
- **Unmonitor from the same menu.** It stops Whisparr wanting new scenes and retracts nothing that
  is already wanted.
- **Do the same for a whole selection**, as one background job that reports in **Settings → Operations → Jobs**.

It also adds a **Missing** tab to studio and performer pages:

- **Browse the scenes Whisparr has for the studio or performer and your library does not**, with
  a status pill on each scene saying whether it is wanted.
- **Search, sort, filter and page through that catalog**, and share the link you end up with.
- **Mark one scene, a selection or the whole list wanted**, downloading nothing.
- **Ask Whisparr to search for one scene or a selection of scenes**, the only actions on that tab
  that download.

It also adds a **Whisparr** tab to a scene's own page, and a Whisparr button to the videos selection
bar:

- **See what Whisparr has for one scene**, and add, monitor, search for or exclude it. When
  Whisparr lacks a file Cove has, **Link my file** gives it that file.
- **Do the same for a selection of scenes**, as one background job. See
  [Control one scene, or a selection of scenes](./whisparr-sync/scenes).

On a studio, performer or scene that Whisparr has, **Open in Whisparr** opens its own page in
Whisparr. Each scene card on the Missing tab has the same link.

It also adds a button to the videos, studios and performers list toolbars:

- **See what Whisparr has for every card on the page**, as one small badge per card reading
  Monitored, Unmonitored, Not added, Excluded, Unknown or No usable ID. Your browser remembers whether the badges are on,
  and turning them on changes nothing in either system. Each card costs one request to your
  instance, so a full page takes a moment. Read [Show Whisparr status on library
  cards](./whisparr-sync/library-status) for where the badges cannot appear and what they deliberately leave
  out.

It also offers a widget for Cove's home dashboard:

- **See at a glance** how many items are in Whisparr's queue, when the last import arrived, and
  whether the setup is finished. See [Whisparr on your dashboard](./whisparr-sync/settings#whisparr-on-your-dashboard).

Read [Monitor a studio or a performer](./whisparr-sync/monitoring) before the first time you use it: the
wider scope makes Whisparr add and want the back catalog, and narrowing the scope again does not
undo it.

For every setting on the tab, see the [Settings reference](./whisparr-sync/settings).

## Network access and credentials

- **It calls outward to Whisparr, with the key you supply.** The instance it talks to is the one you
  configure, and it authenticates with your Whisparr API key.
- **It also calls the metadata source Whisparr uses**, StashDB or ThePornDB, using the key Cove
  already holds for that source. It asks that source how many scenes it has for a studio or
  performer, looks up a studio or performer by name, and gets covers Whisparr does not have and the
  details of scenes Whisparr imports. It asks you for no key of its own.
  Your browser loads each cover image on the Missing tab straight from that source. Those two are
  the only hosts it reaches.
- **Your Whisparr API key stays on the server.** Cove holds it in a table this extension owns and
  never sends it to your browser. Once stored, the settings page shows **Key stored** and nothing
  more. To change or remove it, under **Connection**, select **Change** beside **Whisparr address
  and API key**. Type a new key, or select **Clear stored key**. Then select **Save changes**.
- **One endpoint answers an anonymous caller, and only one.** The import webhook at
  `/api/extensions/com.alextomas955.whisparrsync/callback` has to answer Whisparr, which is another
  application rather than a Cove user, so it is not behind a Cove permission. It is authenticated
  instead by a secret Cove mints and keeps server-side, and a delivery that does not present that
  secret is refused. Every other endpoint this extension exposes requires a Cove permission.
- **The secret is not in the address.** A registration made from the settings page carries it
  in a request header, so proxies and load balancers on the delivery path do not record it. The page
  gives you the same header to add when you set up the webhook in Whisparr yourself. Cove still
  accepts a secret in the address. While deliveries arrive that way the page says so, and the note
  clears itself once one arrives out of the address.
- **Only an action you start can cause a download.** Whisparr downloads because you asked Cove for
  something that needs it, never on a timer and never as a side effect of Cove looking at your
  library.

It also runs no scraper and no downloader code of its own; Whisparr does that work on its own
machine.

## Which Cove you need

Whisparr Sync needs **Cove 1.9.0** or newer. Cove refuses to install an extension that asks for a
newer host than the one you are running, and the extension listing hides a version your Cove is
below, so on an older Cove this extension is not offered to you in the first place.

## In this section

- [Quick start](./whisparr-sync/quick-start) - install, connect Whisparr, add your library, monitor a studio
  and see a download arrive in Cove.
- [Monitor a studio or a performer](./whisparr-sync/monitoring) - the button, the two scopes and what each
  costs, and the same actions in bulk.
- [Link the files you already own](./whisparr-sync/linking) - what Cove creates in your library paths, what
  Whisparr's file list shows afterwards, and the setup it depends on.
- [Browse what you do not own](./whisparr-sync/missing) - the Missing tab, what its number counts, and why a
  control you expected may be absent.
- [Control one scene, or a selection of scenes](./whisparr-sync/scenes) - the scene tab, its
  buttons and the videos selection bar.
- [Show Whisparr status on library cards](./whisparr-sync/library-status) - the toolbar button, the badge on
  each card, what turning the badges on costs, and where no badge can appear.
- [Troubleshooting](./whisparr-sync/troubleshooting) - what each message means when something does not work, and
  the fix.
- [Settings reference](./whisparr-sync/settings) - every setting on the tab, its default and its valid values.
- [Changelog](./whisparr-sync/changelog) - user-facing changes, newest first.

## Install and build

For install, build, and local dev deploy instructions, see the extension's
[README on GitHub](https://github.com/alextomas955/cove-extensions/blob/main/extensions/WhisparrSync/README.md).
