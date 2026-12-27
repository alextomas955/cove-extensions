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

`src/Renamer/Options/` holds the saved settings.

- `RenamerOptions.cs`: the settings and their defaults.
- `OptionsStore.cs`: loads and saves them as one value in Cove's extension store.
- `StoredOptionsConversion.cs` and `OptionsMigration.cs`: convert settings that an older version saved, once.

The UI reads and writes settings only through `GET` and `PUT /options`. The stored value uses the
PascalCase names of the C# record, and the endpoint answers in camelCase. `PUT` replaces the whole value.
It answers `409 MIGRATION_PENDING` while a conversion is waiting, because a save would then overwrite the
only copy of the old rules with blanks.

### Engine

`src/Renamer/Engine/` renders a name from tokens and options. It never touches a disk or a database.

- `Tokenizer.cs`: parses the template into text, tokens and `{ }` groups.
- `MultiValue.cs`: joins `$performers` and `$tags`.
- `ResolutionLabel.cs`: works out the `$resolution` label.
- `FieldRewriter.cs`: applies the replacement rules to token values.
- `Sanitizer.cs`: removes characters that a filename cannot have.
- `LengthReducer.cs`: drops fields until the name fits the length limits.
- `TemplateEngine.cs`: runs these steps and has the token names.

### Planner

`src/Renamer/Planner/` turns a rendered name into a plan per file. It changes nothing.

- `RenamerPlanner.cs`: loads the item, renders each file, and gives it a status. Start here.
- `DestinationResolver.cs` and `RouteLookups.cs`: choose the destination rule.
- `PathConfinement.cs`: refuses a target outside the allowed root.
- `MetadataProjector.cs`: turns a Cove item into tokens. It also makes a title from the filename when an
  item has none. The executor saves that title with the rename. Otherwise the next run would make a title
  from the new name and add the template's text again.
- `IRenamerDataPort.cs`: the interface to Cove's data. The planner sees no Cove type.
- `VolumeClassifier.cs`: decides whether two paths are on the same drive or mount.
- `BatchPreview.cs`: the totals that the confirmation shows.

A page of dry-run rows matches the full scan, because a dry run plans each item on its own. The table has no
column sort for the same reason: a sort would have to plan the whole library to answer one page.

A rename plans up to 1,000 items together, and so does the **Rename selected** confirmation. The items
share the names already given out, so two items that would get one name get different names.

### Execution

`src/Renamer/Execution/` is the only layer that changes files or Cove's records.

- `RenamerExecutor.cs`: runs a plan. For each file it checks the target again, moves the file, saves the
  record, then writes the journal row. If the save fails, it moves the file back.
- `DiskMover.cs`: a move on one drive, with the sidecar files.
- `CrossVolumeMover.cs`: a move between drives.
- `FreeSpaceGuard.cs`: stops a batch that would fill the target drive.
- `EmptySourceFolderCleaner.cs`: deletes a folder that a move left empty, if the setting is on.
- `CoveRenamerDataPort.cs`: the real `IRenamerDataPort`, on Cove's `DbContext`.
- `KindEvents.cs`: tells the rest of Cove which kind of item changed.
- `UndoReplayer.cs` and `UndoStopReason.cs`: put one page of files back, and say why a file stayed.
- `CoveRevertJournal.cs` and `RevertRecords.cs`: write and read the journal, and the records it speaks in.
- `RevertJournalStorage.cs`: the journal's tables and the migration that creates them.

#### The journal

The journal is two tables, `renamer_revert_batches` and `renamer_revert_rows`. A row holds the item, the
file, its old path and what moved with it. The current path is not there, because Cove's database has it.

- A row exists only while its file can still be put back. An undo deletes it when the file is back or has
  left the library. A locked file or a missing drive leaves the row for the next try.
- A batch expires as a whole after 7 days. The next rename or undo deletes it.
- One rename of the whole library is one operation with several batches. Undo puts back all of them.
- Rows are saved in groups of up to 500. If Cove crashes during a rename, the last group can be missing,
  and undo cannot put those files back. Their names and records are still correct.
- Renamer refuses to load when it cannot read the tables, so it never renames without a journal.

### API and jobs

`wire/openapi.json` lists every route. The routes are in the `*Endpoints.cs` files of `Api/`, and the
shapes in `Contracts/`. `Renamer.cs` registers the services and checks the journal at load. These files do
the work:

| File                       | What it runs                                                                     |
| -------------------------- | -------------------------------------------------------------------------------- |
| `Jobs/RenameRunner.cs`     | The **Rename selected** job, and each kind of a whole-library rename             |
| `Jobs/LibraryRenameJob.cs` | The rename of the whole library                                                  |
| `Jobs/LibraryScanJob.cs`   | The dry run of the whole library                                                 |
| `Jobs/ScanAggregator.cs`   | The counts of that dry run. It stores totals and no rows.                        |
| `Jobs/ScanRowPager.cs`     | One page of dry-run rows, planned when the UI asks for it                        |
| `Jobs/RunSummaryStore.cs`  | The saved result of the latest whole-library run                                 |
| `Execution/UndoRun.cs`     | Undo                                                                             |
| `Execution/AutoRenamer.cs` | Auto-rename, after `video.updated` and `image.updated`. It ignores its own save. |
| `Renamer.Data.cs`          | The journal tables that Cove adds to its database                                |

The document cannot show these permission rules:

- Each handler checks the permission again, for the kind in the request: `videos.read` to preview a
  video, `videos.write` to rename it, and the same for `images`, `audios` and `texts`. Cove's route
  check can only ask for any one of them. A route that names no kind accepts any one of them too.
- `/options` needs `extensions.configure` instead.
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

Paths are under `src/Renamer.Ui/src/`. A `*Logic.ts` file has pure logic, with no React and no
requests.

- `index.ts`: registers the settings page and the **Rename selected** handler with Cove. Both names must
  match the C# manifest.
- `settings/`: the Renamer page.
  - `RenamePage.tsx`: the page. Each card is a `*Section.tsx` file.
  - `useRenamerOptions.ts`: loads and saves the settings.
  - `useRenamePreview.ts` and `LivePreviewPane.tsx`: the live preview, from `/preview-sample`.
  - `useRenameLibrary.ts`: **Rename all files**, from the start of the job to its result. It keeps the
    running job when the user leaves the page.
  - `followJob.ts` and `jobFollowLogic.ts`: follow a job. They stop waiting when the job makes no
    progress or its ID stops answering.
  - `EntitySelectField.tsx`, `EntityDestinationsEditor.tsx` and `DestinationField.tsx`: the rule editors.
    A rule stores the item's ID, never its name.
  - `UndoSection.tsx`, `useLastBatch.ts` and `undoLogic.ts`: the undo line and its messages.
- `settings/dry-run/`: the **Dry run** dialog.
  - `DryRunModal.tsx` and `Dialog.tsx`: the dialog.
  - `useLibraryScan.ts`: runs the scan and reads its totals.
  - `useScanRows.ts` and `DryRunRows.tsx`: load and show the rows, a page at a time.
  - `WarningBadge.tsx` and `warningBadgeLogic.ts`: the badges. A new status without a badge fails the
    build.
- `rename-action/`: `renameSelected.ts` previews, asks and starts the job. `confirmSummaryLogic.ts` writes
  the question.
- `common/lib/`: the extension's ID, and the setup of the generated API client.

## Safety invariants

Keep these true when you change the code.

- **The file and its record change together.** A file never moves without its Cove record. If the save
  fails, the file moves back.
- **A rename never overwrites a file.** It adds a number to the name, or skips the file. On Linux and
  macOS two moves at once can overwrite each other, so every move goes through `Movers.MoveNoClobber`.
- **A locked file is skipped.** Renamer never closes the program that has it open.
- **A move between drives copies, checks, then deletes.** It compares the size and a hash before it
  deletes the source. If the source cannot be deleted, the rename counts as done and reports the file
  that stayed. On Linux and macOS each mount counts as a drive.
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
- The UI: `settings/RenamePage.tsx`, then `rename-action/renameSelected.ts`.
