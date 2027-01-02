---
slug: /architecture
sidebar_position: 1
---

# Architecture

How a rename gets from the saved settings to a file moved on disk and a matching change in Cove's
database. Read it to find where a change goes.

Renamer has two halves:

- **Backend:** a .NET 10 class library in `src/Renamer/`. It builds to `Renamer.dll`.
- **UI:** a React and TypeScript bundle in `src/Renamer.Ui/`. It builds to `dist/index.mjs`.

## The pipeline

```text
  ┌──────────┐    ┌──────────────┐    ┌───────────┐    ┌──────────────┐
  │ Options  │ -> │    Engine    │ -> │  Planner  │ -> │  Execution   │
  │ (config) │    │ (render name)│    │ (old→new  │    │ (move + DB,  │
  └──────────┘    └──────────────┘    │  + status)│    │  journal)    │
                                      └───────────┘    └──────────────┘
```

- A **preview** or a **dry run** stops after the planner and changes nothing.
- A **rename** runs the whole chain.
- **Undo** replays the journal in reverse.

## Backend

### Options

`src/Renamer/Options/` holds the settings and their defaults, and saves them as one value in Cove's
extension store. It also converts settings that an older version saved, once.

The UI reads and writes settings only through `GET` and `PUT /options`. The stored value uses the
PascalCase names of the C# record, and the endpoint answers in camelCase. `PUT` replaces the whole value.
It answers `409 MIGRATION_PENDING` while a conversion is waiting, because a save would then overwrite the
only copy of the old rules with blanks.

### Engine

`src/Renamer/Engine/` renders a name from tokens and options. It never touches a disk or a database. It
applies the replacement rules to the token values, fills the template, removes characters that a filename
cannot have, then drops fields until the name fits the length limits.

### Planner

`src/Renamer/Planner/` turns a rendered name into a plan per file. It chooses the destination, refuses a
target outside the allowed root, and gives each file a status. It changes nothing, and it reads Cove's data
only through an interface, so it sees no Cove type.

When an item has no title, the planner makes one from the filename. The executor saves that title with the
rename. Otherwise the next run would make a title from the new name and add the template's text again.

A dry run of the whole library stores totals and no rows. The UI asks for the rows one page at a time, and
the planner plans that page then.

A page of dry-run rows matches the full scan, because a dry run plans each item on its own. The table has no
column sort for the same reason: a sort would have to plan the whole library to answer one page.

A rename plans up to 1,000 items together, and so does the **Rename selected** confirmation. The items
share the names already given out, so two items that would get one name get different names.

A job plans its items twice. The first time it only adds up the bytes to copy, because a run reports its
progress in bytes. Cove works out the time left from that progress.

### Execution

`src/Renamer/Execution/` is the only layer that changes files or Cove's records. For each file, the
executor checks the target again, moves the file and its sidecar files, saves the record, then writes the
journal row. Undo runs here too, one page of files at a time.

Both save the record through `MovedFileSaver.cs`. If the save fails, it moves the file back.

When the extension is turned off, updated or removed, it cancels its jobs and automatic renames. An undo runs in
its request and is not stopped.

A move on one drive and a move between drives are separate code. A batch that would fill the target drive
is stopped. A copy reads the next part of the file while it writes the last one, so both drives work at the
same time.

#### The journal

The journal is two tables, `renamer_revert_batches` and `renamer_revert_rows`. A row holds the item, the
file, its old path and what moved with it. The current path is not there, because Cove's database has it.

- A row exists only while its file can still be put back. An undo deletes it when the file is back or has
  left the library. A locked file or a missing drive leaves the row for the next try.
- When a file is back, its newer rows go too. An automatic rename during a job can be older than the last batch
  of that job, and its row would move the file away again.
- A batch expires as a whole after 7 days. The next rename or undo deletes it.
- One rename of the whole library is one operation with several batches. Undo puts back all of them.
- Rows are saved in groups of up to 500. If Cove crashes during a rename, the last group can be missing,
  and undo cannot put those files back. Their names and records are correct, except for the files that were
  moving at that moment, because a file moves before its record is saved.
- Renamer refuses to load when it cannot read the tables, so it never renames without a journal.

### API and jobs

`wire/openapi.json` lists every route. The routes are in the `*Endpoints.cs` files of `Api/`, and the
shapes in `Contracts/`. `Renamer.cs` registers the services and checks the journal at load. These files do
the work:

| File                       | What it runs                                                                                                                                 |
| -------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------- |
| `Jobs/RenameRunner.cs`     | The **Rename selected** job, and each kind of a whole-library rename                                                                         |
| `Jobs/LibraryRenameJob.cs` | The rename of the whole library                                                                                                              |
| `Jobs/LibraryScanJob.cs`   | The dry run of the whole library                                                                                                             |
| `Jobs/ScanAggregator.cs`   | The counts of that dry run. It stores totals and no rows.                                                                                    |
| `Jobs/ScanRowPager.cs`     | One page of dry-run rows, planned when the UI asks for it                                                                                    |
| `Jobs/RunSummaryStore.cs`  | The saved result of the latest whole-library run                                                                                             |
| `Execution/UndoRun.cs`     | Undo                                                                                                                                         |
| `Execution/AutoRenamer.cs` | Auto-rename, after `video.updated` and `image.updated`. It ignores its own save, an undo, and a job that has more files of the item to move. |
| `Renamer.Data.cs`          | The journal tables that Cove adds to its database                                                                                            |

The document cannot show these permission rules:

- Cove checks the permission that a route declares, before the handler runs. A route can only ask for
  read or write of any one kind.
- The handlers of `/preview` and `/renamer` also check the kind in the request: `videos.read` to preview a
  video, `videos.write` to rename it, and the same for `images`, `audios` and `texts`.
- `/options` needs `extensions.configure` instead.
- A route that shows a full path needs `files.read` too, and so does a dry run, because its counts tell which
  files a path rule matches. Cove hides paths in the same way. These routes are `/preview`, `/scan-library`,
  `/scan-rows`, `/library-paths`, `/options` and `/undo`. The message of a job names no path either, because
  the caller can read it without `files.read`.
- Permission for a kind does not give access to every item of that kind. A request with selected items is
  refused with `403` if the caller cannot write one of them. The response does not name the item.
- A whole-library job gets a copy of the caller, and skips the kinds and items that caller cannot reach.
- Undo refuses as a whole. If the caller cannot read and write every item, no file moves.
- The result of a whole-library run is readable only by the caller who started it. Only the latest run is
  kept, so any other run answers `404`.
- The job bodies, the migrations and auto-rename read Cove's database as System, through
  `RunAsSystem`. A request reads as its caller. The one exception is `/orphaned-rules`, which must tell a
  deleted studio or tag from one the caller cannot see.

Not every surface reaches every kind:

| Surface                               | Kinds                     | Where               |
| ------------------------------------- | ------------------------- | ------------------- |
| Endpoints and their permission checks | video, image, audio, text | `Api/`              |
| **Rename selected**                   | video, image, text        | `GetUIManifest`     |
| Auto-rename                           | video, image              | `Renamer.Events.cs` |

The text action names both `text` and `texts`, because Cove sends the plural from a texts list.

## UI

Paths are under `src/Renamer.Ui/src/`.

- `index.ts` registers the settings page and the **Rename selected** handler with Cove. Both names must
  match the C# manifest.
- `settings/` is the Renamer page: the settings cards, the live preview, **Rename all files** and undo. A
  rule for a studio, performer or tag stores the item's ID, never its name. The page stops waiting for a
  job that makes no progress or whose ID stops answering. A running job stays on screen when the user
  leaves the page and returns.
- `settings/dry-run/` is the **Dry run** dialog. A new status without a badge there fails the build.
- `rename-action/` is **Rename selected**: it previews, asks, then starts the job.
- `common/lib/` has the extension's ID, the labels for skipped files, the error handling of the generated
  API client, and the logic behind the controls in `common/ui/`. The code that sends the client's
  requests through Cove is in `shared/ui-shared/src/extensionRequest.ts`, at the repo root.
- `common/ui/` has the cards, the chip controls, the list editors and the format picker that the settings
  sections use.

## Safety invariants

Keep these true when you change the code.

- **The file and its record change together.** A file never moves without its Cove record. If the save
  fails, the file moves back.
- **A rename never overwrites a file.** It adds a number to the name, or skips the file. On Linux and
  macOS two moves at once can overwrite each other, so every move goes through `Movers.MoveNoClobber`.
- **A move that fails leaves nothing behind.** On Linux and macOS a rename only renames. It never falls
  back to the copy that .NET makes, because that copy stays when the old file cannot be deleted. If the
  system says that the target is on another device, `DiskMover` gives the file to `CrossVolumeMover`.
- **Renamer deletes only what it made.** A failed copy between drives has a random name of its own, so
  Renamer can delete it without a guess. It never deletes a file at the new name.
- **A locked file stays where it is, and counts as failed.** Renamer never closes the program that has it open.
- **Only one rename moves a file.** A rename job, an auto-rename and an undo can run at once. The second one
  that reaches a file skips it. An auto-rename also leaves the names that a running job still has to give,
  or the two renames would block each other's undo.
- **A rename ends with its extension.** Cove does not stop the work of an extension that it turns off or
  updates, so Renamer cancels its own jobs and automatic renames then.
- **A move between drives copies, checks, then deletes.** It compares the size and a hash before it
  deletes the source. A source that changed during the copy stays, and counts as in use. On Linux and
  macOS it asks first if Cove may delete from the old folder, and does not move the file if not. If the source
  still cannot be deleted, the rename counts as done and reports the file that stayed. On Linux and macOS
  each mount counts as a drive.
- **A copy keeps the modified time of the file.** Without it, Cove's next scan takes the file for a changed
  one, and auto-rename renames it again after an undo. On Linux and macOS the copy keeps the permissions
  too. A drive that refuses to store them, such as exFAT, still gets the file.
- **A preview changes nothing.**
- **Nothing grows with the library.** No stored value, response or list in memory has one entry per file.
  Do not limit the rows instead, because a shortened dry run looks complete.
- **A background read runs as System, and a request does not.** Without System, Cove can return zero rows
  with no error. With it, a request would show items the caller cannot see.
- **No host assembly ships.** See
  [Host-provided assemblies](https://alextomas955.github.io/cove-extensions/contributing/architecture#host-provided-assemblies).

## Where to start reading

- A rename: `RenamerPlanner.cs`, then `RenamerExecutor.cs`.
- The live preview: `TemplateEngine.cs`, then `PreviewSampleAsync` in `Api/PreviewEndpoints.cs`.
- The UI: `settings/RenamePage.tsx`, then `rename-action/renameSelected.tsx`.
