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

## What it does

- **[See what you do not own](./whisparr-sync/missing).** A **Missing** tab on each studio and
  performer page lists the scenes Whisparr has and you do not.
- **[Monitor a studio or a performer](./whisparr-sync/monitoring).** A Whisparr button on their pages
  starts and stops monitoring, adds your scenes and starts a search.
- **[Control one scene, or a selection](./whisparr-sync/scenes).** A **Whisparr** tab on each scene
  page adds, monitors, searches for or excludes the scene. The selection bars do the same for many.
- **[Link the files you already own](./whisparr-sync/linking).** Whisparr then knows which scenes you
  have. None of your files are moved, copied or renamed.
- **Import downloads.** When Whisparr imports a file, Cove adds it to your library with its details.
- **[Show Whisparr status on cards](./whisparr-sync/library-status).** A button in the list toolbars
  puts a small badge on each video, studio and performer card.
- **[Follow it on your dashboard](./whisparr-sync/settings#whisparr-on-your-dashboard).** A widget
  shows Whisparr's queue and the last import.

You connect Whisparr and choose how this works on the **Whisparr Sync** tab, under **Settings →
Extensions**. The [Settings reference](./whisparr-sync/settings) lists every setting. When something
does not work, see [Troubleshooting](./whisparr-sync/troubleshooting).

## What can download

Only the search actions ask Whisparr to search. A monitored scene can also download when your
indexers offer it. Read [Monitor a studio or a performer](./whisparr-sync/monitoring) before you
monitor a whole studio: Whisparr can then download its older scenes too, and choosing new releases
only later does not undo that.

## What it connects to

- **Whisparr**, with the API key you enter. Cove stores the key and never sends it to your browser.
- **The metadata source Whisparr uses**, StashDB or ThePornDB, with the key Cove already has for it.
  Cove reads scene counts, names, details and covers there. Your browser loads the covers on the
  Missing tab from that source.
- **Whisparr calls Cove** when it imports a file. The call carries a secret that Cove made, and Cove
  refuses a call without it. Everything else in Whisparr Sync needs a Cove permission. See [Who can
  open and change these
  settings](./whisparr-sync/settings#who-can-open-and-change-these-settings).

## What you need

- Cove 1.9.0 or newer. An older Cove does not offer Whisparr Sync.
- Whisparr v5. Older versions do not work.

The [Quick start](./whisparr-sync/quick-start) lists the rest.
