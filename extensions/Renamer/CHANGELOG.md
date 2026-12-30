# Changelog

User-facing changes, newest first.

## 0.7.0 - Fixes for renames that could lose files, and Cove 1.9.0 is needed

**Upgrade Cove to 1.9.0 first, then update Renamer.** This version fixes several ways in which a rename
could lose a file, so do not wait long. Cove versions below 1.9.0 cannot install it. The minimum moved
because 1.9.0 is the first Cove release with the fix for a .NET vulnerability (CVE-2026-128145).

**Undo your last rename before you update, if you use Renamer 0.3.0 or older and still want to undo it.**
This version cannot read the undo record that those versions saved, and removes it.

**Do a dry run before your first rename.** When Cove knows only the year or the month of a date, the name
now has only that part: `2019`, where it was `2019-01-01`. Files with an invented day in their name get a
new name at their next rename, also an automatic one. If your folder template has `$date`, they also move.

### Files that could be lost

- **Two items with the same new name.** When two items got the same new name at the same moment, the second
  file could replace the first on Linux, in Docker and on macOS. Now Renamer keeps both, and the second gets
  a number, such as `(1)`. A dry run of the whole library shows such names without the number.
- **A file that another program still writes to.** When Renamer moved such a file to another drive, the end
  of the file could be lost. Now the original stays where it is, and Renamer reports it as in use.
- **A destination folder that is not there.** When the drive of a destination was not connected, Renamer
  could create the folder on another disk and move files into it, for example on Linux and in Docker. Now it
  skips those files and says why. If the drive leaves an empty folder behind, Renamer cannot see that.
- **Subtitles of another video.** A rename of `Beach` could also take the subtitles of `Beach 2`. Now a
  subtitle moves only with its own video.
- **Library folders.** The option that deletes a source folder when a move leaves it empty could delete one
  of your library folders. Now it never does.

### Who can see and do what

- **Security fix: a slash in a setting can no longer move files out of your library.** This was possible with
  a slash in the replacement for illegal characters, the replacement for spaces or the duplicate suffix. Now
  Renamer removes slashes from these settings. If you had one there, files may already be outside your
  library. The update does not move them back.
- **Check the roles you made yourself.** Before, Renamer showed full file paths also to accounts from which
  Cove hides them. Now the settings, the preview, the dry run, **Rename selected** and undo need the
  `files.read` permission. Cove's Admin and Member roles have it. As before, the Renamer page also needs
  `extensions.configure` and `system.settings.write`.
- **Undo needs the read and the write permission** for each kind of item in the rename. Before, an undo by
  an account that could not read an item removed the item's undo record.
- **Renamer shows a dry run or a library rename only to the account that started it.** Cove's own job list
  can still show the progress and the number of files to other accounts.

### Rules and settings

- **The switches of the studio, tag and source path rules now work.** Before, a switch only hid the rules,
  and they still moved files. Your rules stay on after the update. To stop them, turn the switch off.
- **Check your rules for an empty path.** A source path or exclude rule with an empty path and **regex** on
  matched every file. Now it matches none. Files that such an exclude rule held back can be renamed. Files
  that such a source path rule sent to a folder can move to another one, such as your default destination.
- **Select your preset again** if a name starts with a dash. The presets **Studio - Title [Res]**,
  **Date - Title** and **Performers - Title** left the dash when the first part was missing. A template that
  you saved does not change.

### Undo and automatic renames

- **An undone rename stays undone until the item changes again.** Before, with automatic rename on, Renamer
  renamed the file again at once.
- **An undo that was interrupted can be run again** and finishes the rest. A rename that changed only upper
  and lower case can be undone too.
- **Automatic renames run one after the other.** When a file could not be moved because it was in use, Cove's
  log now names it.

### Clearer results

- **Rename all files** asks you to confirm. When files failed, its message is no longer green and says that
  Cove's log names them.
- A dry run and **Rename selected** now say when a file is skipped because it is not organized.
- A file that moves to another drive keeps its modified time and, on Linux and macOS, its permissions.

### If you use Renamer's API

- `GET /last-scan` is now `GET /last-scan/{runId}`. `POST /scan-library` returns the `runId`.
- `PUT /options` answers 200 with the saved settings, where it answered 204.
- Errors with a short value in `code` are now `application/problem+json`. When a permission is missing, Cove
  can still answer with its own `application/json`.
- In `scan-library` and `scan-rows`, `options` is a JSON object, not a string. In `scan-rows`, `bucket` no
  longer accepts `all` or an empty string. Leave it out to get all rows.
- Several response fields and values were renamed or removed. Compare your client with
  `extensions/Renamer/wire/openapi.json` in the repository.

## 0.6.0 - Resolution labels that match Cove, and a settings page you can scan

**This version needs Cove 1.7.0.** Below that, Cove will not load it, and 0.5.0 keeps working until
you upgrade. Cove moved favourite performers, tags and studios from one shared flag to each user's
own, which is what the dropped sort below depended on; Renamer is now built and tested against the
host that stores them that way.

**Do a dry run before your first rename.** Resolution labels and frame rates have changed, so a file
you renamed under an older version can work out to a different name if you rename it again. Nothing
renames on its own, and the dry run shows you every name that would change before anything touches
disk.

**If you sorted performers by favourites, that setting is gone.** It now reads **Name (A→Z)**, which
is the order it has produced since Cove made favourites per-user. Your other settings are untouched
and there is nothing to do.

### Resolution labels now match the badge Cove shows

`$resolution` reads the same as the resolution shown on the item, so your filename and the badge no
longer disagree.

- Large sizes get their own labels. `4K`, `5K`, `6K`, `7K`, `8K` and `HUGE` replace the single `4k`
  that every size from 4K upwards used to collapse into. Note the capital K.
- `540p` stays `540p` instead of rounding down to `480p`.
- Small frames are labelled more coarsely. A 768 x 432 frame is now `480p`, where it used to render
  its exact height as `432p`. Use `$height` to keep `432p`. A frame under 144 pixels on its longer
  edge gets no label at all.
- A portrait video is labelled like the landscape video of the same shape. A 1080 x 1920 video is
  `1080p`, not `1440p`.
- A file Cove has no width and height for gets no label, the same pair Cove needs for its own badge.

Where Renamer has no label to write, the bracketed group in your template drops instead of
rendering, and a label already in your title is left alone rather than removed with nothing put
back. If the name was too long and the label had to be dropped to fit, the title's label goes with
it, so the drop shortens the name.

A find-and-replace rule now applies only to the token it names. A rule on the width or the height no
longer rewrites the resolution in your name, and a rule on the resolution reaches the label Renamer
computed, which it could not before.

### `$height` is a label, not a number

`$height` now renders the frame height with a `p` after it, so a 768 x 432 frame is `432p` where it
used to be `432`. From 2160 pixels high it is `4K`, `5K`, `6K`, `7K` or `8K`, the labels Cove uses.
A file with no height stored gets no `$height`, so its bracketed group drops instead of rendering
`0`. A label already at the end of the title is not repeated. A find-and-replace rule on `$height`
now sees the label, for example `1080p`. `$width` is unchanged and is still a plain number.

### `$frameRate` is rounded

`$frameRate` renders to two decimals, so a 23.976fps file reads `23.98` where it used to read
`23.976023976023978`. Cove stores the rate as the exact fraction a camera records at, and Renamer
was writing every digit of it into the name. Two decimals is what Cove itself shows for the same
file, so the name and the number beside it in your library now agree. A whole-number rate stays
whole: 25 and 60 are unchanged.

### Sorting performers by favourites is gone

The **Favorites first, then name** order is no longer offered, and a saved setting that used it now
reads **Name (A→Z)**. Nothing else in your settings changes, and there is nothing to do.

Cove made a favourite each user's own rather than one flag on the performer. A filename is the same
for everyone who sees the library, so there is no longer one favourite list it could be ordered by.
Since that change the order has sorted by name regardless of what the setting said, so names you get
now are the names you were already getting.

### A settings page you can scan

- The page is one stack of titled cards, each with its own header. Undo moved to a footer row at the
  bottom.
- The token list appears once, under **Filename**, and tints the tokens your filename or folder
  template already uses, so you can see what is in play at a glance. **Required fields** and **Drop
  order** now take a token by typing: search the list, then pick with the arrow keys or the mouse. A
  name outside the list is still accepted.
- **Destination routing** states the whole precedence order in one place: excludes, unorganized,
  tag, studio, source path, then the kind's own folder and the default. It used to appear in
  fragments that disagreed with each other.
- Settings that did not say what they do were renamed. The performer and tag lists are now **Only
  include** and **Never include**, the toggles are **Remove spaces from studio names** and
  **Convert accents to plain ASCII**, and a **Max count** left empty reads **No limit**.
- Descriptions now match what each control actually does. Removing spaces from a studio name affects
  the filename too, not only folders. A stripped article is removed once, from the start of the
  title. A performer is dropped from the title only on a whole-word match, so a name sitting inside
  a longer name is kept. A gender you leave out of **Gender order** sorts last rather than being
  dropped. Under **Advanced**, each control is named once instead of carrying a heading and a second
  label for the same thing.
- Messages, badges and hints use plain punctuation. The badge for a rename that failed and was put
  back reads **Failed and rolled back**, and the token boxes say **Type to add a token**.

### A dry run that states each number once

- The row of totals above the table is gone, because the filter buttons already carry them. A button
  with no rows behind it is hidden rather than shown greyed out and unclickable.
- A row that will not be renamed shows no new name, and its badge says why.
- The search box says how many rows it is filtering, and the line under the table states the total
  once your whole library has been read.
- The Save bar steps aside while the dry-run dialog is open, instead of sitting over it with a
  clickable Save button.

### For API users

- The preview and dry-run endpoints now report an in-place rename with the status `rename`. It
  used to read `renamer`. A dry-run summary saved by an earlier version reads as no dry run yet, so
  run a new one after upgrading.
- `POST /renamer-library` now also returns a `runId`. `GET /last-library-rename/{runId}` returns that
  run's counts: files renamed, skipped and failed, and the kinds that stopped for lack of space.
- `PUT /options` now stores a null list or a length cap below 1 as its default. It used to store
  the value as sent and replace it only when the settings were next read.

### Fixes

- **Rename all files** no longer scans the whole library before it starts. The scan only worded the
  banner, and on a large library it doubled the work with no progress shown. The banner now reports
  what the rename itself did: how many files it renamed, skipped and failed, and which kinds stopped
  early for lack of space.
- A whole-library rename that fails or is cancelled partway no longer says nothing was changed.
  The banner says some files may already be renamed and points you to the undo line.
- On macOS, a source-path rule now matches a path that differs from it only in letter case, the way
  Renamer already compares file names there.
- The Job Drawer names a whole-library run **Rename library** and an empty one **Nothing to
  rename.** They read "Renamer library" and "Nothing to renamer."
- On macOS, the dry run now shows the numbered suffix a file gets when its new name differs from a
  sibling's only in upper and lower case. The rename already added the suffix; the dry run showed
  both files under the one name.
- With **Delete the source folder when a move leaves it empty** on, a source folder that is a
  symlink is now left alone. Renamer used to delete the empty folder the link pointed at, which
  could be outside your library, and leave a broken link behind.
- The dead **Rename selected** row under Settings -> Operations -> Extension Tasks is gone. Its
  **Run** button sent no selection and did nothing. **Rename selected** on your lists works as
  before.
- Someone whose Cove role can read only text documents now sees the undo footer and the live
  preview. Both used to refuse them with a permission error.
- If the settings page cannot load your saved settings, it now says so and offers **Retry**. It
  used to show "Loading settings" forever.
- **Required fields** now accepts `performers`, `tags` and `resolution`. Adding any of them used to
  skip every item, even ones that had the value, because the check never saw those three tokens.
  The check now reads each field the way your filename renders it, find-and-replace rules included,
  so the dry run and the live preview agree about what gets skipped.
- A source-path pattern that takes too long to check now leaves the file where it is, with the
  badge **A regex rule timed out** naming the pattern. Before, a timed-out exclude rule let the file
  be renamed anyway, and a timed-out routing rule sent it to the default folder.
- Clicking the heading above a list of tags, performers or studios no longer deletes the first entry
  from it. It used to remove one with no message shown and nothing to put it back.
- The note beside **Undo last rename** now says what undo does: it reverts the most recent rename
  that still has files to put back. It used to say only one batch is kept, which was out of date.
- A screen reader now announces the name of each tag, performer and studio list's search box, for
  example "Exclude by tag". The box used to be read with no name.
- The progress bar of a rename no longer steps backwards while files are renamed in parallel.

## 0.5.0 - Text documents, and each kind settled on its own

**Needs Cove 1.5.0.** An older host does not load Renamer at all - no Rename tab under Settings ->
Extensions, no "Rename selected" on your lists - so stay on 0.4.0 until you have upgraded Cove. No
feature below needs 1.5.0; the floor moved because 1.5.0 is the host release this version is built
and tested against. If you are on 1.3.1 and do not want to upgrade Cove, 0.4.0 keeps working.

- **Renamer now renames text documents.** They join videos, images and audio: the same templates,
  the same dry run, the same undo. A **Rename selected** action appears on your text lists, and you
  need `texts.write` in Cove to use it. Nothing about the other kinds changes.
- **Each kind can be turned off on its own.** A new _Per kind_ list inside _Where files go_ has one
  row per kind, with an **Exclude** button on each. A kind turned off is left out of the dry run and out of **Rename all files** entirely, so
  it adds nothing to the counts; selecting items of that kind and using **Rename selected** reports
  them as skipped and names the kind in the reason. Every kind starts on, which is what Renamer did
  before.
- **Each kind can have its own destination folder.** Press **Own folder** on a kind's row and its
  items go there when no routing rule matches them - text documents to one tree and
  videos to another, say. This is a default, not an override: an item matched by a tag, studio,
  source-path or unorganized rule still goes where that rule says, so nothing you have already routed
  by hand moves.
- **Undoing a text rename now announces the right kind.** The undo path published a video-updated
  event for every kind. Nothing was renamed wrongly, but other parts of Cove watching for the change
  were told about the wrong sort of item.

## 0.4.0 — Undo you can retry, and one that survives the next rename

**Needs Cove 1.3.1.** An older host does not load Renamer at all — no Rename tab under Settings →
Extensions, no "Rename selected" on your lists — so stay on 0.3.0 until you have upgraded Cove.
Nothing here is a feature you lose. A floor exists at all because Renamer relies on the host
publishing entity events for bulk mutations; without those, editing several items at once renames one
of them and says nothing about the rest. It sits at 1.3.1 rather than 1.3.0 because that is the host
release Renamer is built against, and 1.3.1 is a patch on 1.3.0 — if you are on 1.3.0 the upgrade is
a small one.

- **A rename no longer lengthens the filename every time it runs.** With _Use filename as title when
  none is set_ on, an item with no title borrowed one from its own filename — the name the previous
  run wrote — so any template holding more than `$title` added its decorations again on each pass:
  `raw clip.mkv` became `2021-03-14 - raw clip [4k].mkv`, then
  `2021-03-14 - 2021-03-14 - raw clip [4k].mkv`, and on until the path was too long to write. The
  derived title is now saved onto the item in the same save as the rename, so a second run finds a real
  title and changes nothing. A title you typed yourself is never overwritten, and nothing is written
  when the setting is off. With _Auto-rename on update_ also on, an item holding more than one file
  could keep re-triggering itself after a single edit; that stops too.
- **The duration format setting now works.** `$duration` renders through whatever you pick under Token
  settings, so a template using it produces the name the live preview showed. Before, the setting was
  offered and ignored: every file got its duration as a raw number of seconds whichever format was
  chosen. A format .NET rejects falls back to those raw seconds rather than failing the rename.
- **A destination is now a library path you pick, plus the folders made under it.** Every
  destination - the default _Where files go_, the unorganized route, and each per-studio, per-tag and
  source-path rule - has the same two parts: **Under**, chosen from the library paths you configured
  in Cove, and a **folder template** rendered beneath it. You no longer type a path anywhere, so
  moving a folder in Cove no longer leaves a rule pointing at nothing.
- **A folder template no longer buries files one level deeper on every run.** A rule with a folder
  template but no destination used to measure from the file's own parent folder, which is the
  previous run's output, so each pass appended the rendered folder again until the path got too long
  to write. It now measures from the Cove library path that holds the file, so a second run over the
  same library changes nothing.
- **A rule that cannot be honoured says so instead of guessing.** The dry run and the log now name
  three reasons an item was left alone: its destination measures from a library path and the file is
  under none; the root the rule names is no longer one of Cove's library paths; or the resulting path
  is longer than the path limit.
  None of them fall back to another destination, so a broken rule never relocates files somewhere you
  did not choose.
- **Your existing destination rules are converted once, on the first load after this upgrade.** Each
  stored path is split into the library path containing it plus the rest as a folder template, which
  names the same folder - so nothing moves on the first run afterwards. A rule whose path lies under
  no Cove library path is dropped and named in the log; its items follow the default destination from
  then on. The conversion needs at least one library path configured in Cove and waits until there is
  one. Until it has run, the settings page says so and turns **Save** off: your stored folders show as
  blank there, so a save from it would have replaced them with nothing and left no copy anywhere.
- **The _Relocate unmatched items_ switch is gone, and the default destination replaces it.** An item
  matching no rule now takes _Where files go_, the same field the live preview has always shown. It
  ships naming no root and no folder, which renames in place and moves nothing.
- **_Allowed roots_ is gone.** Every destination is a Cove library path plus a relative template, so
  a rename is already confined to your library and the list could only narrow that further. Any roots
  you had are ignored and dropped the next time settings are saved; nothing about where files land
  changes. The _Advanced routing & safety_ card is now _Source-path destinations_, which is what it
  still holds.
- **A cross-drive move that cannot fit is warned about before it runs, not after it fails.**
  Renaming onto another drive copies to a temporary name beside the destination first, and that
  temporary path is longer than the final one. The dry run only ever measured the final path, so a
  destination just inside _Full-path max length_ previewed as a clean move and then failed at the
  filesystem. Such a row now carries a red **Too long to copy across drives** badge, and the confirm
  before a rename says how many files are affected and what to shorten.
- **Numbering a name to avoid a clash can no longer push the path over the length limit.** _Full-path
  max length_ was measured against the name your template produced, and the number appended to free a
  name already taken was added afterwards — so a file sitting just inside the limit was previewed as a
  clean rename and then written, or attempted, at a path past it. The length is now measured again once
  the final numbered name is settled, both when the dry run plans it and again at the moment of the
  rename, where a name already taken since the dry run can add a longer number. Such a file is reported
  as **Skipped — path too long** and left exactly where it is.
- **A rename no longer erases the undo of the one before it.** The undo record moved out of Cove's
  extension-data store and into a table Renamer owns, so a background auto-rename no longer destroys
  the record of a deliberate 500-file run. Each rename is kept for 7 days and then expires. The
  5,000-file limit is unchanged: a rename past it is still not recorded, and the confirmation dialog
  and the dry-run footer still say so before it runs.
- **A file that can't go back stays pending instead of spending the whole undo.** Undoing used to
  mark a rename spent as soon as one file came back, so files blocked by an occupied name or an
  unmounted drive could never be retried. Now each file is retired only when it is actually settled;
  fix the cause and undo again, and it finishes exactly the work that is left.
- **Subtitles and other companion files come back with their video.** An undo replays the companion
  moves the rename actually made, and writes each caption's original filename back only when its file
  really moved back. A companion that cannot be restored no longer blocks its video's undo — the
  video is restored and the companion is reported.
- **A companion file's stored name is now really written on rename.** The caption rename in the
  forward direction silently did nothing outside tests, leaving Cove's record naming a file the move
  had just taken away.
- **An undo pending from an earlier version is carried over, not thrown away.** The first load after
  this upgrade moves it into the new table and removes the two old keys. It runs once.
- **Undoing a very large rename no longer risks the settings page.** The undo response listed every
  file that could not go back, so a big undo answered with a list as long as the problem. It now
  reports how many hit each kind of problem plus a short example of each, and the full detail goes to
  Cove's log where it belongs. The message you see counts every affected file, not just the examples.
- **The undo panel can say how much of a rename is left.** The last-rename line now carries how many
  files are still restorable and how many can never go back, so a partly-undone rename describes
  itself instead of looking finished. The confirmation and the button quote the number of files still
  to move rather than the size the rename started at.
- **The undo panel shows the date its window closes, and stops offering an undo it cannot promise.**
  The last-rename line ends with that rename's own expiry date instead of a static "kept for 7 days"
  note. Past it the line reads "undo expired" and the button is withheld: the files may still be where
  the rename left them, but the next rename drops the record with no further warning.
- **A whole-library rename now says how far one undo reaches.** A run across several media kinds
  records each kind separately and a single undo replays one record, so the success banner closes with
  "Undo covers only the last media kind in this run." rather than leaving that to be discovered.
- **Renaming into a folder that does not exist yet, on a drive you allowed, now works.** The safety
  check that keeps a move inside your allowed folders was refusing every destination whose nearest
  existing parent was a drive root - which is the ordinary case of allowing a whole drive and letting
  Renamer create the folder. Nothing was lost or moved wrongly; the rename was simply refused.
- **A cross-drive copy can no longer collide with another copy of the same file.** The temporary name
  a copy writes under is now unique per attempt, so two runs touching the same destination cannot
  overwrite each other's in-progress file.
- **A skipped file says which kind of problem it hit.** "Locked or already there" is now two separate
  reasons, and a permission refusal, a copy that read back wrong, and a cancelled run each carry their
  own reason instead of being grouped with ordinary skips. Every reason a dry run can produce now has
  a badge of its own in the table, so no row lands in _Needs attention_ without saying why.
- **Auto-rename can no longer chase its own tail.** Renaming a file makes Cove announce that the item
  changed, which is what wakes auto-rename in the first place - so auto-rename was hearing its own
  work. It stopped only when a second pass found nothing left to do, and two destination rules that
  send a file back and forth never reach that point. Auto-rename now ignores the announcement its own
  rename caused, so one edit means one rename whatever your rules say. A later edit of the same item
  is still picked up.
- **Renamer's entry in Cove's extension list now shows the right link and the full description.** The
  link pointed at a repository that does not hold this extension, and the description was a single
  sentence that left out which permissions a rename needs and the fact that Renamer makes no network
  calls. Both were duplicated in code, where they silently won over the manifest that had the correct
  text; the manifest is now the only place either is written.
- **A tag or performer rule now follows a rename.** Tag and performer rules were remembered by name,
  so renaming one in Cove quietly stopped its rule from matching, and two spellings of one name routed
  to two separate destination folders. Every rule now remembers the tag or performer itself: rename it
  in Cove and the rule keeps applying, while the rendered filename picks up the new name.
- **Your existing tag and performer rules are converted once, on the first load after this upgrade.**
  A rule naming a tag or performer that no longer exists in your library is dropped, and each dropped
  rule is named in the log so you can see what went. Two spellings of one name collapse into a single
  rule. Studio rules and path rules are untouched. Until that conversion has run, the settings page
  says so and turns **Save** off: it cannot show rules stored by name, so a save from it would have
  replaced them with nothing and left no copy anywhere. Restart Cove and reload the page.
- **Picking a studio, tag or performer now uses Cove's own picker.** It searches your library as you
  type instead of loading every tag and performer in the library the moment you open the field, so the
  settings page stays fast on a large library. It also will not create a new tag or performer from the
  settings page - add it in Cove first, then pick it here.
- **A rename or dry run that stops responding now ends with a message instead of waiting forever.** If
  the job stops reporting progress, or Cove stops answering about it at all, Renamer stops waiting and
  tells you, rather than leaving the button disabled and asking about the job once a second for as long
  as the page stays open. A rename that ends this way says the library may already have changed,
  because it may have - the job can still be running. A job that keeps reporting is never given up on,
  however long it takes.
- **Renamer now states that it renames audio, which it has been doing all along.** The manifest
  described video and image only, so Cove's extension list understated both what Renamer touches and
  the permissions it asks for — which is what you read before granting it access. It now declares all
  three kinds and all three pairs: `videos.read`/`videos.write`, `images.read`/`images.write` and
  `audios.read`/`audios.write`. Nothing about renaming changed. **Rename selected** and _Auto-rename on
  update_ remain video and image only, so rename audio from the Rename settings page.
- **A rename that had nothing to do no longer repeats itself on Windows.** A file already sitting at
  its computed destination compared unequal to its own path, because Cove supplies a folder path with
  the platform's own separator while Renamer's target came back forward-slashed. So the file was planned
  as a move to where it already was, and with _Auto-rename on update_ on, each pass raised the event
  that started the next. Both paths are now normalized before the comparison, and a file at its
  destination is reported as needing no change.
- **A settings page left open no longer breaks once your session refreshes.** The panel's calls went
  out with no credential attached, and two of the three routes it used to read and write your settings
  were not routes Cove serves at all. Every call now goes through the host's authenticated fetch and the
  routes Cove actually exposes, so a save or a dry run started after your access token lapses succeeds
  instead of failing.
- **The Rename settings page recovers instead of coming up blank.** Two host behaviours could leave it
  unreachable: a failed fetch of the settings chunk painted an error on the right address, and a page
  opened before Cove finished loading extensions was switched to a built-in tab with the address
  rewritten. The panel now retries through both cases within one budget rather than waiting forever.
- **The dry run no longer stops part-way through a large library.** The server reads your library in
  stages, and a stage can go by holding nothing that matches the filter you picked. Such a stage
  changed nothing on screen, and the table only asked for another one when the row count moved — so a
  narrow filter came up a handful of rows in, said the server had paused, and told you to scroll a
  table with nothing left to scroll. The table now follows the search through empty stages by itself,
  and the line under it reports how many items have been checked so far rather than asking you to
  keep going.
- **The live preview no longer shows the result for settings you have moved on from.** Each edit sends
  a fresh preview, and a slow one issued earlier could answer after a later one and repaint the pane
  over it — so the sample names under your template could be the names some earlier version of it
  produced. A superseded answer is now discarded, and the request it replaces is cancelled.
- **The dry run's warning badges are visible again on a released Cove.** The amber and red pills asked
  for two Tailwind utilities that Cove's prebuilt stylesheet does not contain, so they rendered with no
  fill at all and no error anywhere. They now carry their fill directly, built from Cove's own colour
  variables so they still follow your theme.
- **A sidecar listed in a different case than the file on disk now moves with it.** _Also move sidecar
  files with these extensions_ documented a case-insensitive match, but the lookup only behaved that
  way where the filesystem did — so `SRT` next to a `clip.srt` worked on Windows and silently did
  nothing on a case-sensitive volume, which is what Cove's own container runs on. The comparison is now
  done in Renamer, and a moved sidecar keeps the extension casing it had on disk.
- **An undo that did not happen no longer reports success.** When the undo request failed outright —
  Cove restarting, the network dropping — the panel still showed _Undone — your files were moved back to
  their original names_. It now reports the failure and leaves the undo available to retry.
- **The rename confirm counts every kind of skip.** The dialog you approve a rename from counted only
  some of the reasons an item is left alone, so a selection where every item was excluded by a rule
  showed no skip line at all and read as though everything would be renamed. Every reason is counted
  now, and the box says which.
- **A cross-drive move states a size you can read.** The line naming how much is about to move across
  drives was always written in gigabytes, so anything under roughly 50 MB read as _0.0 GB_ — nothing,
  in the one dialog whose job is to say how much. Each size now uses a unit that fits it.
- **A failed preview stops pretending it is still loading.** When the live preview could not be built,
  the pane showed the error and a _Rendering preview…_ spinner underneath it, forever.
- **Three smaller corrections in the settings panel.** The `mm-ss` duration example showed `83-45` for
  a 1h 23m 45s file where the format produces `23-45`; a destination hint told you to pick a library
  root "beside it" on a Cove with no library paths configured, where no picker is drawn; and the dot
  marking a failed save drew no colour at all, because the shade it asked for is not in Cove's
  stylesheet.
- **A skipped rename now says why it was skipped.** A move that did not happen was reported as
  _Skipped — file in use_ whatever stopped it, so a permission Cove does not have, a copy that failed
  its content check, and a shutdown part-way through a large move all read as a locked file — and the
  advice that follows from each is different. Each now reports its own reason: _Skipped — permission
  denied_, _Skipped — copy did not verify_, and _Skipped — cancelled_.
- **With _Auto-rename on update_ on, an edit is no longer swallowed after a rename that could not
  run.** When every file of an edited item was skipped — a name already taken at the destination, say —
  the hook stayed muted for that item, so your next edit of it was ignored and nothing said so. It
  now acts on the next edit.
- **A dry run or library rename now finishes for an account that is not the owner.** Renamer watched a
  run through one of Cove's own endpoints, and from Cove 1.3.1 that endpoint answers only to accounts
  with unrestricted read. So for anyone else the run started and then appeared to stall, ending in
  _"Cove stopped answering when asked about this job"_ — the work usually finished, but the panel could
  not see it. Renamer now reports its own progress, and only for its own runs.
- **A per-studio or per-tag rule now says when its studio or tag is gone.** Merging or deleting one
  leaves the rule pointing at something Cove no longer has, and it quietly stops applying — files it
  used to route now follow your default destination instead. The rule used to show an endless
  _"Loading studio…"_, so there was nothing to notice. It now reads _"Deleted studio (was #210) — this
  rule no longer applies"_, and you can remove the row. Nothing is deleted for you.
- **Renamer's endpoints now say who may call them, and an account with no Renamer permission is turned
  away before it reaches them.** Cove was logging a warning at every startup that these endpoints
  declared nothing and so accepted anonymous callers; each one always checked the caller itself and
  refused, but the check now happens at the door as well. Every route asks for the read or write
  permission its own work needs.
- **A rename that succeeded is no longer undone behind your back.** Renamer moves the file, saves
  Cove's record, then writes the entry that makes the rename undoable. If that last write failed, the
  file was moved back to its old name while Cove's record kept the new one — so the library and the
  disk disagreed, and the row blamed a database failure that had not happened. A failure there now
  leaves the rename in place and says on that row that its undo was not recorded.
- **A long name containing an emoji is no longer cut in half mid-character.** Shortening a name to fit
  _Filename max length_ counted storage units rather than characters, so a cut landing inside an emoji
  — or one of the less common Chinese, Japanese and Korean characters — left half of one behind and
  produced a name the filesystem refuses. The cut now falls on a character boundary.
- **The progress bar for a whole-library rename no longer goes backwards.** A run covering more than
  one media kind took each kind from nothing to complete in turn, so the bar filled, jumped back to
  the start and filled again, once per kind. It now advances once, across the whole run.
- **The banner after a whole-library rename no longer states a count of renamed files it never
  learned.** It read "Renamed 412 files, 9 skipped", but both figures came from the dry run that ran
  first, and a file that scan planned can still be skipped when the rename reaches it. It now reads
  "Rename finished. The scan found 412 files to rename, 9 skipped" — the same figures, attributed to
  where they came from. Dry-run again to see where the library stands afterwards.

## 0.3.0 — Undo that cannot grow without bound

- **Undo no longer grows without limit, and says up front when it won't cover a rename.** The undo
  record kept one line per renamed file, for every rename that had not been undone, in a single Cove
  extension-data value — the same shape that made the dry run break a large library in 0.2.1. It is
  now bounded three ways: it holds only the most recent rename, each line carries only what a restore
  needs, and a rename of more than **5,000 files** is not recorded at all. When a rename is over that
  limit, the confirmation dialog and the dry-run footer both say so **before** it runs, so a rename
  is either fully reversible or plainly not — never half-restorable. In practice a rename you start
  from a list selection stays undoable; a whole-library rename usually does not.
- **Any undo pending from before this upgrade is cleared — once.** An oversized record left by an
  earlier version is discarded the first time this version loads, without Cove having to read it;
  reading it is the failure being fixed. It is a one-time step, not a recurring one: after that, undo
  persists across restarts exactly as before. Nothing else about your library or settings is touched.
- **If a rename can't be undone, re-running is the recovery path.** Change the template, dry-run it,
  and rename again — the names come from your metadata either way. What no re-run can do is restore
  the names your files had before Renamer first touched them; nothing records those. The dry run is
  the check that matters before a first rename, and the docs now say so where they used to point at
  undo.

## 0.2.1

- **The whole-library dry run no longer breaks the settings page — or the server — on a large
  library.** Each scan stored one row per file in a single Cove extension-data value. Because Cove
  serves an extension's stored values as one payload, a library of about a million files grew that
  value past the limit: every read of the Rename settings page failed with a server error, and
  because each attempt had to hold the whole value in memory, repeated attempts could exhaust the
  server's memory and stop Cove altogether. Reinstalling did not clear it, because Cove keeps
  extension data by design. A scan now stores only counts and the move summary, and the dry-run rows
  are computed a page at a time as you scroll. If you are already affected, upgrading fixes it: the
  oversized value is deleted the first time this version loads, with no database surgery needed.
- **Dry-run search now runs on the server.** The search box filters the same three things it always
  did — current path, new path, destination folder — case-insensitively, but the matching now happens
  as pages are fetched instead of over a fully-downloaded table. Status filtering is driven by the
  scan's own counts, so the segment totals are exact and no longer shift as you change the filter.
- **The dry-run table loads as you scroll, and says where it has got to.** Rows arrive a page at a
  time instead of all at once, so the modal opens at any library size. The line under the table
  reports how many rows are loaded and whether more remain; on a large library, a narrow filter makes
  the server search in stages, and it tells you it paused rather than implying there is nothing left
  to find.
- **Dry-run column sorting has been removed.** Sorting by name or destination needs every row at once,
  which is exactly what no longer exists anywhere — and sorting on the server would mean planning your
  whole library to answer one screenful. Rows now appear in scan order (videos, then images, then
  audio, each in library order), which the table states, and the filter and the search cover what the
  sorts were mostly used for. A control that cannot tell the truth is better removed than left looking
  like it works.
- **Moves between two mounts are now recognised as cross-drive on Linux and macOS.** A volume was
  identified by its path root, which is `/` for every path on those systems — so a move from one mount
  to another was treated as a same-drive rename. The file still arrived, but the cross-drive safeguards
  did not run: no free-space check before the batch, no copy verification, and no heavy-batch
  confirmation in the preview. A volume is now identified by its mount point there (drive root on
  Windows, unchanged), so those moves take the verified copy path and report as cross-drive in the
  preview. Renames within one mount are unaffected.

## 0.2.0 — Full-page settings

- **Settings render as a full page.** The Rename settings tab now uses Cove's page-layout settings
  (`SettingsTabLayout.Page`): the extension owns the whole tab canvas — one flat page with
  section-divider headers and the live preview — instead of the host wrapping it in a "Settings
  provided by…" card. Same location (Settings → Extensions → Rename) and same controls; only the
  container changed.
- **Requires Cove `1.0.0`.** Renamer 0.2.0 baselines on the Cove 1.0.0 release, so `minCoveVersion`
  is `1.0.0`. (The full-page settings capability it uses shipped in 0.9.1.)

## 0.1.0 — Initial release

The first release of Renamer — bulk-rename and optionally relocate your Cove media from metadata,
safely and previewably.

- **Naming templates** — token templates for the filename and an optional folder path, with
  optional `{ … }` groups that drop out when their tokens are empty. Multi-value controls for
  performers and tags, character/length safety (including Windows MAX_PATH handling), case
  transforms, and ASCII transliteration.
- **Preview, rename, and undo** — a "Rename selected" bulk action on video and image lists with a
  confirm-before-disk dialog and a progress-reporting background job; a strictly read-only live
  dry-run of the planned old→new changes; and one-click undo of the most recent batch. The undo
  panel refreshes as soon as a rename finishes.
- **Whole-library dry run** — preview every planned change across the library in a sortable,
  searchable table with a live progress bar, an N-of-M count, and an estimated time left. Run the
  rename from the same view once you're happy.
- **Destination routing** — route files to per-studio, per-tag, per-source-path, default, and
  unorganized destinations, including across drives, using a copy → verify → delete move that never
  loses a file. Field rewriting (studio-name squeeze, per-field find/replace, article stripping,
  duplicate-segment collapse) and an opt-in pre-routing exclude system (by tag, studio, or path).
  Cross-volume and same-volume concurrency are tunable from the Advanced settings.
- **Safety** — DB-authoritative rename/move that never orphans a file: collision suffixing, sidecar
  handling, volume-aware undo, and a revert log. A move that can't be reconciled with the database is
  rolled back rather than left half-applied. Each action requires the permission for the entity kind
  it touches (videos, images, or audios), and scan results are scoped to the kinds you can read.
  Every rename, move, undo, and auto-rename is written to Cove's log, with a per-batch summary you
  can audit.
- **A dedicated settings home** — a **Settings → Extensions → Rename** tab with friendly controls
  (dropdowns, toggles, inline token hints with "did you mean" suggestions), a sticky live preview,
  and a sortable, searchable dry-run table. Optional, off-by-default auto-rename on metadata update
  (recorded as its own undoable batch).
- **Verified against Cove 0.8.0** — installs, previews, renames, and undoes correctly on the 0.8.0
  runtime; `minCoveVersion` is `0.7.1`.
